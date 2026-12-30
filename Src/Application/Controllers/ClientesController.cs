using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Application.UseCases;
using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Infrastructure.Repositories;

namespace ProximoTurnoApi.Application.Controllers;

[Route("api/clientes")]
[ApiController]
public class ClientesController(ILogger<ClientesController> logger,
                            IClienteRepository _repository,
                            CadastroCliente _cadastroClienteUseCase,
                            AtualizarCliente _atualizarClienteUseCase,
                            AtualizarStatusCliente _atualizarStatusClienteUseCase,
                            EnviarEmailsClientes _enviarEmailsClientes,
                            ExcluirContaCliente _excluirContaClienteUseCase,
                            ILoginExternoRepository _loginExternoRepository,
                            UserManager<Usuario> _userManager) : ControllerBasico(logger) {

    /// <summary>
    /// Um usuário consegue logar quando já definiu uma senha ou vinculou o Google, e não está bloqueado por lockout.
    /// Clientes importados possuem usuário sem senha, então aparecem como login inativo.
    /// </summary>
    private async Task<bool> PodeLogarAsync(Usuario? usuario) =>
        usuario is not null
        && (usuario.PasswordHash is not null || (await _userManager.GetLoginsAsync(usuario)).Count > 0)
        && !(usuario.LockoutEnabled && usuario.LockoutEnd > DateTimeOffset.UtcNow);

    /// <summary>Resolve o login de vários clientes de uma vez, evitando uma consulta por linha do grid.</summary>
    private async Task<Dictionary<string, bool>> ObterLoginAtivoPorEmailAsync(IEnumerable<string> emails) {
        var normalizados = emails.Select(e => e.ToUpperInvariant()).ToHashSet();

        // O filtro é aplicado em memória porque o provider MySQL não traduz um Contains sobre
        // coleção ("Expression '@normalizados' ... does not have a type mapping assigned").
        // Só as cinco colunas necessárias são trazidas, e a tabela tem a ordem de grandeza da
        // própria lista de clientes que o grid já carrega.
        var usuarios = await _userManager.Users
            .Select(u => new { u.Id, u.NormalizedEmail, u.PasswordHash, u.LockoutEnabled, u.LockoutEnd })
            .ToListAsync();
        var comLoginExterno = await _loginExternoRepository.ObterIdsUsuariosAsync();

        var agora = DateTimeOffset.UtcNow;
        return usuarios
            .Where(u => u.NormalizedEmail is not null && normalizados.Contains(u.NormalizedEmail))
            .ToDictionary(
                u => u.NormalizedEmail!,
                u => (u.PasswordHash is not null || comLoginExterno.Contains(u.Id)) && !(u.LockoutEnabled && u.LockoutEnd > agora));
    }

    [HttpGet]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> GetClientes(FiltroClienteDTO filtro) {
        _logger.LogInformation("Recuperando clientes.");
        return await EncapsulateRequestAsync(async () => {
            var clientes = await _repository.GetAllAsync(filtro);
            var loginAtivo = await ObterLoginAtivoPorEmailAsync(clientes.Select(c => c.Email));

            var dtos = clientes.Select(c => {
                var dto = ClienteDTO.FromModel(c);
                dto.LoginAtivo = loginAtivo.GetValueOrDefault(c.Email.ToUpperInvariant());
                return dto;
            });

            // O login vem do Identity e é resolvido em memória, então o filtro também é aplicado aqui.
            if (filtro.LoginAtivo.HasValue) {
                dtos = dtos.Where(d => d.LoginAtivo == filtro.LoginAtivo.Value);
            }

            return Ok(ApiResultDTO<List<ClienteDTO>>.CreateSuccessResult(dtos.ToList(), "Clientes recuperados com sucesso."));
        });
    }

    [HttpGet("{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> GetCliente([FromRoute] int id) {
        return await EncapsulateRequestAsync(async () => {
            var cliente = await _repository.GetByIdAsync(id);
            if (cliente == null) {
                return NotFound(ApiResultDTO<ClienteDTO>.CreateFailureResult($"Cliente de id {id} não encontrado."));
            }
            var dto = ClienteDTO.FromModel(cliente);
            dto.LoginAtivo = await PodeLogarAsync(await _userManager.FindByEmailAsync(cliente.Email));

            return Ok(ApiResultDTO<ClienteDTO>.CreateSuccessResult(dto, "Cliente recuperado com sucesso."));
        });
    }

    [HttpGet("{id:int}/perfil")]
    [Authorize]
    public async Task<IActionResult> GetPerfilCliente([FromRoute] int id) {
        return await EncapsulateRequestAsync(async () => {
            var user = await _userManager.GetUserAsync(User);
            if (user is null) {
                _logger.LogWarning("Usuário logado não encontrado.");
                return NotFound();
            }
            var idCliente = await _repository.GetIdByEmailAsync(user.Email ?? "");
            if (idCliente != id && !await _userManager.IsInRoleAsync(user, Roles.Admin)) {
                _logger.LogWarning("Usuário logado tentou acessar o perfil de outro cliente.");
                return Forbid();
            }
            var cliente = await _repository.GetByIdAsync(id);
            if (cliente == null) {
                return NotFound(ApiResultDTO<ClienteDTO>.CreateFailureResult($"Cliente de id {id} não encontrado."));
            }
            if (cliente.DataAnonimizacao is not null) {
                return NotFound(ApiResultDTO<ClienteDTO>.CreateFailureResult($"Cliente de id {id} não encontrado."));
            }
            //Futuramente podemos ter um outro DTO para diferenciar o perfil do cliente usado por um admin e o perfil do cliente usado pelo próprio cliente
            return Ok(ApiResultDTO<ClienteDTO>.CreateSuccessResult(ClienteDTO.FromModel(cliente), "Cliente recuperado com sucesso."));
        });
    }

    [HttpPut("{id:int}")]
    [Authorize]
    public async Task<IActionResult> PutCliente([FromRoute] int id, [FromBody] ClienteDTO cliente) {
        return await EncapsulateRequestAsync(async () => {
            if (id != cliente.Id) {
                return BadRequest(ApiResultDTO<ClienteDTO>.CreateFailureResult("ID do cliente na URL não corresponde ao ID no corpo da requisição."));
            }
            var user = await _userManager.GetUserAsync(User);
            if (user is null) {
                _logger.LogWarning("Usuário logado não encontrado.");
                return Unauthorized();
            }
            var idCliente = await _repository.GetIdByEmailAsync(user.Email ?? "");
            var isAdmin = await _userManager.IsInRoleAsync(user, Roles.Admin);
            if (idCliente != id && !isAdmin) {
                _logger.LogWarning("Usuário logado tentou atualizar o perfil de outro cliente.");
                return Forbid();
            }
            var result = await _atualizarClienteUseCase.ExecuteAsync(cliente, podeAlterarParceiro: isAdmin);
            if (!result) {
                return BadRequest(ApiResultDTO<ClienteDTO>.CreateFailureResult(_atualizarClienteUseCase.AggregateErrors()));
            }
            return Ok(ApiResultDTO<ClienteDTO>.CreateSuccessResult(null, "Cliente atualizado com sucesso."));
        });
    }

    [HttpPost]
    public async Task<IActionResult> PostCliente([FromBody] ClienteDTO clienteDto, [FromQuery] bool enviarEmail = true) {
        return await EncapsulateRequestAsync(async () => {
            // Endpoint anônimo: apenas um Admin pode suprimir o e-mail de ativação, caso contrário
            // seria possível criar contas em nome de terceiros sem que o dono do e-mail seja avisado.
            var enviarEmailAtivacao = enviarEmail || !User.IsInRole(Roles.Admin);

            var idCliente = await _cadastroClienteUseCase.ExecuteAsync(clienteDto, enviarEmailAtivacao, podeDefinirParceiro: User.IsInRole(Roles.Admin));
            if (idCliente == 0) {
                return BadRequest(ApiResultDTO<ClienteDTO>.CreateFailureResult(_cadastroClienteUseCase.AggregateErrors()));
            }
            return Ok(ApiResultDTO<ClienteDTO>.CreateSuccessResult(new ClienteDTO() { Id = idCliente }, "Cliente criado com sucesso."));
        });
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> DeleteCliente([FromRoute] int id) {
        return await EncapsulateRequestAsync(async () => {
            var result = await _atualizarStatusClienteUseCase.ExecuteAsync(id, false, User);
            if (!result) {
                return NotFound(ApiResultDTO<ClienteDTO>.CreateFailureResult(_atualizarStatusClienteUseCase.AggregateErrors()));
            }
            return Ok(ApiResultDTO<ClienteDTO>.CreateSuccessResult(null, "Cliente inativado com sucesso."));
        });
    }

    [HttpPost("{id:int}/ativar")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AtivarCliente([FromRoute] int id) {
        return await EncapsulateRequestAsync(async () => {
            var result = await _atualizarStatusClienteUseCase.ExecuteAsync(id, true, User);
            if (!result) {
                return NotFound(ApiResultDTO<ClienteDTO>.CreateFailureResult(_atualizarStatusClienteUseCase.AggregateErrors()));
            }
            return Ok(ApiResultDTO<ClienteDTO>.CreateSuccessResult(null, "Cliente ativado com sucesso."));
        });
    }

    [HttpPost("enviar-email")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> EnviarEmail([FromBody] EnviarEmailsClientesRequest dto) =>
        await EncapsulateRequestAsync(async () => {
            var result = await _enviarEmailsClientes.ExecuteAsync(dto);
            if (!_enviarEmailsClientes.IsValid) {
                var notification = _enviarEmailsClientes.Notifications.FirstOrDefault();
                if (notification?.Type == UseCaseNotificationType.NotFound)
                    return NotFound(ApiResultDTO<object>.CreateFailureResult(_enviarEmailsClientes.AggregateErrors()));

                return BadRequest(ApiResultDTO<object>.CreateFailureResult(_enviarEmailsClientes.AggregateErrors()));
            }

            return Ok(ApiResultDTO<object>.CreateSuccessResult(null, "Emails enviados com sucesso."));
        });

    /// <summary>
    /// Exclusão de conta pelo titular (LGPD Art. 18, VI). O próprio cliente precisa informar a
    /// senha; um Admin pode executar sem senha para atender pedidos vindos por outros canais.
    /// </summary>
    [HttpDelete("{id:int}/conta")]
    [Authorize]
    public async Task<IActionResult> ExcluirConta([FromRoute] int id, [FromBody] ExcluirContaRequestDTO? request) {
        return await EncapsulateRequestAsync(async () => {
            var usuarioLogado = await _userManager.GetUserAsync(User);
            if (usuarioLogado is null) {
                return Unauthorized();
            }

            var isAdmin = await _userManager.IsInRoleAsync(usuarioLogado, Roles.Admin);
            var idClienteLogado = await _repository.GetIdByEmailAsync(usuarioLogado.Email ?? "");
            if (!isAdmin && idClienteLogado != id) {
                _logger.LogWarning("Usuário logado tentou excluir a conta de outro cliente.");
                return Forbid();
            }

            var sucesso = await _excluirContaClienteUseCase.ExecuteAsync(id, request?.Senha, isAdmin, usuarioLogado.Id);
            if (sucesso) {
                return Ok(ApiResultDTO<object>.CreateSuccessResult(null, "Conta excluída com sucesso."));
            }

            // Pedidos em aberto viram 409 para o frontend montar uma tela própria, em vez de
            // um 400 indistinguível de "senha incorreta".
            if (_excluirContaClienteUseCase.PedidosEmAberto.Count > 0) {
                // Montado na mão porque isto é uma falha que carrega dados: CreateFailureResult
                // zera o Data e CreateSuccessResult marcaria Success = true.
                return Conflict(new ApiResultDTO<List<PedidoEmAbertoDTO>> {
                    Success = false,
                    Message = _excluirContaClienteUseCase.AggregateErrors(),
                    Data = [.. _excluirContaClienteUseCase.PedidosEmAberto]
                });
            }

            var notification = _excluirContaClienteUseCase.Notifications.FirstOrDefault();
            if (notification?.Type == UseCaseNotificationType.NotFound) {
                return NotFound(ApiResultDTO<object>.CreateFailureResult(_excluirContaClienteUseCase.AggregateErrors()));
            }

            return BadRequest(ApiResultDTO<object>.CreateFailureResult(_excluirContaClienteUseCase.AggregateErrors()));
        });
    }
}
