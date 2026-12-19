using System.Collections.Immutable;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Domain;
using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Infrastructure.Repositories;
using ProximoTurnoApi.Infrastructure.Services;

namespace ProximoTurnoApi.Application.UseCases;

public class CadastroPedido(IPedidoRepository pedidoRepository,
    IJogoRepository _jogoRepository,
    IClienteRepository _clienteRepository,
    ICategoriaPeriodoCache _categoriaPeriodoCache,
    UserManager<Usuario> _userManager,
    ValidarCupom _validarCupom,
    IContratoQueue _contratoQueue,
    INotificationService _notificationService,
    IConfiguracaoLojaRepository _configuracaoLojaRepository,
    IHostEnvironment hostEnvironment,
    IReservasCarrinho _reservasCarrinho,
    ILogger<CadastroPedido> logger) : PedidoUseCaseBasico(pedidoRepository) {

    public const string MensagemLojaFechada = "A loja está fechada no momento e não está recebendo novos pedidos.";
    public const string MensagemCopiaConcorrente = "Um dos jogos acabou de ser alugado por outro cliente. Atualize o carrinho e tente de novo.";

    /// <summary>
    /// As reservas de carrinho do próprio usuário não barram o pedido e são liberadas quando ele é
    /// salvo. As de outros usuários barram, menos para o admin, que passa por cima delas.
    /// </summary>
    public async Task<int> ExecuteAsync(ClaimsPrincipal userClaim, NovoPedidoDTO novoPedidoDto) {
        logger.LogInformation("Iniciando cadastro de novo pedido.");
        var user = await _userManager.GetUserAsync(userClaim);
        Cliente? cliente = null;
        var admin = user != null && await _userManager.IsInRoleAsync(user, Roles.Admin);

        // Loja fechada barra os pedidos dos clientes; o admin continua podendo lançar pedidos.
        if (!admin && (await _configuracaoLojaRepository.GetAsync())?.LojaFechada == true) {
            logger.LogWarning("Pedido recusado: a loja está fechada (usuário {UserEmail}).", user?.Email ?? "desconhecido");
            AddNotification(UseCaseNotification.Create(UseCaseNotificationType.BadRequest, MensagemLojaFechada));
            return 0;
        }

        if (!PodeInformarDescontoManual(novoPedidoDto.DescontoManual, admin)) {
            logger.LogWarning("Pedido recusado: desconto manual informado por quem não é admin ({UserEmail}).", user?.Email ?? "desconhecido");
            return 0;
        }

        if (admin && novoPedidoDto.IdCliente.HasValue) {
            cliente = await _clienteRepository.GetByIdAsync(novoPedidoDto.IdCliente.Value);
            if (cliente is null) {
                logger.LogWarning("Falha ao cadastrar pedido: Cliente de ID {ClienteId} não encontrado.", novoPedidoDto.IdCliente.Value);
                AddNotification(UseCaseNotification.Create(UseCaseNotificationType.BadRequest, $"Cliente de ID {novoPedidoDto.IdCliente.Value} não encontrado."));
                return 0;
            }
        } else {
            cliente = await _clienteRepository.GetByEmailAsync(user?.Email ?? "");
            if (cliente is null) {
                logger.LogWarning("Falha ao cadastrar pedido: Usuário {UserEmail} não está vinculado a nenhum cliente.", user?.Email ?? "desconhecido");
                AddNotification(UseCaseNotification.Create(UseCaseNotificationType.Forbid, "Usuário não logado ou não vinculado a nenhum cliente."));
                return 0;
            }
        }

        var idUsuario = user?.Id;
        Func<int, int>? seguradasPorOutros = admin ? null : idJogo => _reservasCarrinho.SeguradasPorOutros(idJogo, idUsuario);
        var pedido = new Pedido(cliente, novoPedidoDto.MetodoPagamento, novoPedidoDto.MetodoEntrega);
        foreach (var item in novoPedidoDto.Items) {
            var resultValidacao = await ValidarAdicionarItem(item, _jogoRepository, _categoriaPeriodoCache, seguradasPorOutros);
            if (!IsValid) {
                logger.LogWarning("Falha na validação do item do pedido para o jogo ID {JogoId}.", item.IdJogo);
                return 0;
            }

            var itemPedido = new ItemPedido() {
                JogoCopia = resultValidacao.Value.copia!,
                IdPeriodo = resultValidacao.Value.periodo.IdPeriodo,
                Valor = resultValidacao.Value.periodo.Valor,
                DataDevolucao = pedido.CalcularDataDevolucao(resultValidacao.Value.periodo.QuantidadeDias)
            };

            if (!pedido.AdicionarItem(itemPedido)) {
                logger.LogWarning("Regra de negócio impediu adição de item ao pedido: {Errors}", string.Join(", ", pedido.Notifications.Select(n => n.Message)));
                IReadOnlyCollection<UseCaseNotification> notifications = pedido.Notifications.Select(n => UseCaseNotification.Create(UseCaseNotificationType.BadRequest, n.Message)).ToList();
                AddNotifications(notifications);
                return 0;
            }
        }

        if (!string.IsNullOrWhiteSpace(novoPedidoDto.CupomCodigo)) {
            var validacao = await _validarCupom.ExecuteAsync(new ValidarCupomDTO {
                Codigo = novoPedidoDto.CupomCodigo,
                IdCliente = cliente.Id,
                Itens = novoPedidoDto.Items.Select(i => new ItemCupomValidacaoDTO {
                    IdJogo = i.IdJogo,
                    IdPeriodo = i.IdPeriodo
                }).ToList()
            });

            if (!validacao.Valido) {
                logger.LogWarning("Falha ao aplicar cupom no pedido: {Mensagem}", validacao.Mensagem);
                AddNotification(UseCaseNotification.Create(UseCaseNotificationType.BadRequest, validacao.Mensagem ?? "Cupom inválido."));
                return 0;
            }

            if (validacao.IdCupom.HasValue) {
                AplicarCupomValidado(pedido, validacao, _categoriaPeriodoCache);

                if (!pedido.IsValid) {
                    logger.LogWarning("Falha ao aplicar regras de negócio do cupom: {Errors}", string.Join(", ", pedido.Notifications.Select(n => n.Message)));
                    IReadOnlyCollection<UseCaseNotification> notifications = pedido.Notifications.Select(n => UseCaseNotification.Create(UseCaseNotificationType.BadRequest, n.Message)).ToList();
                    AddNotifications(notifications);
                    return 0;
                }
            } else {
                logger.LogWarning("Validação do cupom retornou sucesso mas ID do cupom está ausente.");
                AddNotification(UseCaseNotification.Create(UseCaseNotificationType.BadRequest, "Erro ao associar o cupom."));
                return 0;
            }
        }

        if (!AplicarDescontoManual(pedido, novoPedidoDto.DescontoManual)) {
            logger.LogWarning("Desconto manual recusado no cadastro de pedido: {Errors}", AggregateErrors());
            return 0;
        }

        try {
            try {
                await _pedidoRepository.SaveAsync(pedido);
            } catch (DbUpdateConcurrencyException ex) {
                // Outro pedido mudou o status da cópia entre a leitura e o save: nada deste pedido foi gravado.
                logger.LogWarning(ex, "Pedido recusado: cópia alterada por outra requisição ao salvar (cliente {ClienteId}).", cliente.Id);
                AddNotification(UseCaseNotification.Create(UseCaseNotificationType.BadRequest, MensagemCopiaConcorrente));
                return 0;
            }
            logger.LogInformation("Pedido {PedidoId} cadastrado com sucesso para o cliente {ClienteId}.", pedido.Id, cliente.Id);

            // As cópias agora estão Reservadas no banco; a reserva do carrinho contaria em dobro.
            if (idUsuario is not null) {
                foreach (var item in novoPedidoDto.Items) {
                    _reservasCarrinho.Liberar(idUsuario, item.IdJogo);
                }
            }

            if (!hostEnvironment.IsDevelopment()) {
                try {
                    var pedidoCompleto = await _pedidoRepository.GetByIdAsync(pedido.Id) ?? pedido;
                    await _notificationService.EnviarNotificacaoNovoPedidoAsync(pedidoCompleto);
                } catch (Exception ex) {
                    logger.LogError(ex, "Erro inesperado ao despachar notificações do novo pedido {PedidoId}.", pedido.Id);
                }
            }

            // Enfileira a geração de contrato de forma assíncrona
            _contratoQueue.Enfileirar(pedido.Id);

            return pedido.Id;
        } catch (Exception ex) {
            logger.LogError(ex, "Erro fatal ao salvar o pedido no banco de dados.");
            throw;
        }
    }

    private async Task<int?> BuscarIdClienteLogado(string email) {
        return await _clienteRepository.GetIdByEmailAsync(email);
    }
}