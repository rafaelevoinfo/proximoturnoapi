using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Domain;
using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Infrastructure.Repositories;
using ProximoTurnoApi.Infrastructure.Services;

namespace ProximoTurnoApi.Application.UseCases;

public class PedidoUseCaseBasico(IPedidoRepository pedidoRepository) : UseCaseBasico {
    protected readonly IPedidoRepository _pedidoRepository = pedidoRepository;

    public const string MensagemDescontoSoAdmin = "Somente a loja pode informar desconto manual.";

    /// <summary>Desconto manual é só do admin. Sem permissão, notifica Forbid e devolve false.</summary>
    protected bool PodeInformarDescontoManual(decimal? descontoManual, bool admin) {
        if (descontoManual is null || admin) {
            return true;
        }
        AddNotification(UseCaseNotification.Create(UseCaseNotificationType.Forbid, MensagemDescontoSoAdmin));
        return false;
    }

    /// <summary>
    /// Aplica o desconto manual informado (null não mexe). Chamar depois do cupom: o limite do
    /// desconto é o valor do pedido já com o cupom descontado.
    /// </summary>
    protected bool AplicarDescontoManual(Pedido pedido, decimal? descontoManual) {
        if (descontoManual is null || pedido.DefinirDescontoManual(descontoManual.Value)) {
            return true;
        }
        IReadOnlyCollection<UseCaseNotification> erros = pedido.Notifications.Select(n => UseCaseNotification.Create(UseCaseNotificationType.BadRequest, n.Message)).ToList();
        AddNotifications(erros);
        return false;
    }

    /// <summary>
    /// Admin altera qualquer pedido; cliente, só os próprios. Sem permissão, adiciona uma
    /// notificação Forbid, que o controller devolve como 403.
    /// </summary>
    protected bool PodeAlterar(SolicitantePedido solicitante, Pedido pedido) {
        if (solicitante.Admin || (solicitante.IdCliente is not null && solicitante.IdCliente == pedido.Cliente?.Id)) {
            return true;
        }

        AddNotification(UseCaseNotification.Create(UseCaseNotificationType.Forbid, "Você não tem permissão para alterar este pedido."));
        return false;
    }

    /// <summary>
    /// Aplica um cupom já validado: desconto comum, ou, na extensão de prazo, troca o período dos
    /// itens pelo menor da categoria e fixa a devolução na data do cupom, exceto onde o admin informou a data.
    /// </summary>
    protected static void AplicarCupomValidado(Pedido pedido, ValidacaoCupomResultadoDTO validacao, ICategoriaPeriodoCache cache, Func<ItemPedido, bool>? dataInformadaPeloAdmin = null) {
        if (validacao.TipoDesconto == TipoDesconto.ExtensaoPrazo && validacao.DataDevolucao.HasValue) {
            pedido.AplicarCupomExtensaoPrazo(validacao.IdCupom!.Value, validacao.DataDevolucao.Value, cache, dataInformadaPeloAdmin);
        } else {
            pedido.AplicarCupom(validacao.IdCupom!.Value, validacao.ValorDescontoCalculado);
        }
    }

    /// <param name="seguradasPorOutros">
    /// Cópias do jogo seguradas em carrinhos de outros clientes. Elas seguem Disponíveis no
    /// banco, mas só podem ir para o pedido se sobrar cópia além delas. Null ignora os carrinhos.
    /// </param>
    protected async Task<(JogoCopia copia, CategoriaPeriodoInfo periodo)?> ValidarAdicionarItem(NovoItemPedidoDTO item, IJogoRepository jogoRepository, ICategoriaPeriodoCache cache, Func<int, int>? seguradasPorOutros = null) {
        var copias = await jogoRepository.GetAllCopiasByIdJogoAsync(item.IdJogo);
        var disponiveis = copias?.Where(c => c.Status == StatusJogo.Disponivel).ToList() ?? [];
        var copia = disponiveis.FirstOrDefault();

        if (copia is not null && seguradasPorOutros is not null && seguradasPorOutros(item.IdJogo) >= disponiveis.Count) {
            var jogoSegurado = await jogoRepository.GetResumoByIdAsync(item.IdJogo);
            AddNotification(UseCaseNotification.Create(UseCaseNotificationType.BadRequest,
                $"O jogo \"{jogoSegurado?.Nome ?? "desconhecido"}\" está reservado no carrinho de outro cliente. Tente de novo em alguns minutos."));
            return null;
        }

        if (copia is null) {
            var jogoNaoDisp = await jogoRepository.GetResumoByIdAsync(item.IdJogo);
            AddNotification(UseCaseNotification.Create(UseCaseNotificationType.BadRequest, $"Não há cópias disponíveis do jogo \"{jogoNaoDisp?.Nome ?? "desconhecido"}\""));
            return null;
        }

        // Descobre a categoria do jogo (carrega o resumo se necessário)
        var idCategoriaJogo = copia.Jogo?.IdCategoria;
        if (idCategoriaJogo is null) {
            var jogo = await jogoRepository.GetResumoByIdAsync(item.IdJogo);
            idCategoriaJogo = jogo?.IdCategoria;
        }

        if (idCategoriaJogo is null || idCategoriaJogo == 0) {
            AddNotification(UseCaseNotification.Create(UseCaseNotificationType.BadRequest, "Categoria do jogo não foi encontrada"));
            return null;
        }

        if (!cache.TryGetPeriodo(item.IdPeriodo, out var periodo) || periodo!.IdCategoria != idCategoriaJogo) {
            AddNotification(UseCaseNotification.Create(UseCaseNotificationType.BadRequest, "A categoria deste jogo não permite o período informado."));
            return null;
        }

        if (!IsValid)
            return null;

        return (copia, periodo);
    }
}
