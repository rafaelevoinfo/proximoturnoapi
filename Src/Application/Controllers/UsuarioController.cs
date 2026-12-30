
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Application.UseCases;
using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Infrastructure.Repositories;
using ProximoTurnoApi.Infrastructure.Services;

namespace ProximoTurnoApi.Application.Controllers;

[Route("api/usuarios")]
[ApiController]
public class UsuarioController(ILogger<UsuarioController> logger, UserManager<Usuario> _userManager, IClienteRepository _clienteRepository, IConfiguration _configuration, IResetSenhaLinkService _resetSenhaLinkService) : ControllerBasico(logger) {

    [HttpGet("logado")]
    [Authorize]
    public async Task<IActionResult> Get() {
        _logger.LogInformation("Recuperando informações do usuário logado.");
        return await EncapsulateRequestAsync(async () => {
            var user = await _userManager.GetUserAsync(User);
            if (user is null) {
                _logger.LogWarning("Usuário logado não encontrado.");
                return NotFound();
            }

            var cliente = await _clienteRepository.GetByEmailAsync(user.Email ?? "");

            var usuarioDto = new UsuarioDTO() {
                Id = user.Id,
                Nome = user.Nome ?? user.Email ?? "",
                Email = user.Email ?? "",
                IsAdmin = await _userManager.IsInRoleAsync(user, Roles.Admin),
                IdCliente = cliente?.Id,
                IdParceiro = cliente?.IdParceiro
            };
            return Ok(ApiResultDTO<UsuarioDTO>.CreateSuccessResult(usuarioDto));
        });
    }

    /// <summary>
    /// Troca o ID token do Google pelo mesmo Bearer token do /api/login. Responde 404 com
    /// nome e e-mail quando a conta Google é válida mas ainda não tem cadastro.
    /// </summary>
    [HttpPost("login-google")]
    public async Task<IActionResult> LoginGoogle([FromBody] LoginGoogleRequestDTO request,
                                                 [FromServices] LoginGoogle loginGoogle,
                                                 [FromServices] SignInManager<Usuario> signInManager) {
        return await EncapsulateRequestAsync(async () => {
            var usuario = await loginGoogle.EntrarAsync(request.Credencial);
            if (loginGoogle.CadastroPendente is { } pendente) {
                return NotFound(new ApiResultDTO<CadastroPendenteGoogleDTO> {
                    Success = false,
                    Message = "Complete seu cadastro para continuar.",
                    Data = new CadastroPendenteGoogleDTO(pendente.Email, pendente.Nome)
                });
            }
            return await ResponderLoginGoogleAsync(usuario, loginGoogle, signInManager);
        });
    }

    /// <summary>Cria o cliente com o e-mail da conta Google e já devolve o Bearer token.</summary>
    [HttpPost("cadastro-google")]
    public async Task<IActionResult> CadastroGoogle([FromBody] CadastroGoogleRequestDTO request,
                                                    [FromServices] LoginGoogle loginGoogle,
                                                    [FromServices] SignInManager<Usuario> signInManager) {
        return await EncapsulateRequestAsync(async () =>
            await ResponderLoginGoogleAsync(
                await loginGoogle.CadastrarAsync(request.Credencial, request.Cliente), loginGoogle, signInManager));
    }

    private async Task<IActionResult> ResponderLoginGoogleAsync(Usuario? usuario, LoginGoogle loginGoogle, SignInManager<Usuario> signInManager) {
        if (usuario is null) {
            return BadRequest(ApiResultDTO<string>.CreateFailureResult(loginGoogle.AggregateErrors()));
        }
        var principal = await signInManager.CreateUserPrincipalAsync(usuario);
        return SignIn(principal, IdentityConstants.BearerScheme);
    }

    [HttpGet("resetarSenha")]
    public async Task<IActionResult> ResetPassword(string email, [FromServices] IEmailSender<Usuario> emailService) {
        _logger.LogInformation("Iniciando processo de reset de senha.");
        return await EncapsulateRequestAsync(async () => {
            var user = await _userManager.FindByEmailAsync(email);
            if (user is null) {
                _logger.LogWarning("Foi feita uma tentativa de reset de senha para um email não cadastrado: {Email}", email);
                return NotFound();
            }

            var resetLink = await _resetSenhaLinkService.GerarLinkAsync(email);
            if (resetLink == null) {
                return NotFound();
            }

            await emailService.SendPasswordResetLinkAsync(user, email, resetLink);
            return Ok();
        });
    }
}