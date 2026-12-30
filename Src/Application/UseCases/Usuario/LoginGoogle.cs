using Microsoft.AspNetCore.Identity;
using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Infrastructure.Repositories;
using ProximoTurnoApi.Infrastructure.Services;
using UsuarioIdentity = ProximoTurnoApi.Infrastructure.Models.Usuario;

namespace ProximoTurnoApi.Application.UseCases;

/// <summary>
/// Resolve o usuário do Identity a partir da conta Google. Quem já tem cadastro com o mesmo
/// e-mail é vinculado no primeiro acesso; quem não tem precisa completar o cadastro, porque
/// telefone e endereço são obrigatórios e o Google não os fornece.
/// </summary>
public class LoginGoogle(
    IValidadorTokenGoogle _validador,
    UserManager<UsuarioIdentity> _userManager,
    IClienteRepository _clienteRepository,
    CadastroCliente _cadastroCliente,
    ILogger<LoginGoogle> logger) : UseCaseBasico {

    public const string Provedor = "Google";

    /// <summary>Preenchido quando a conta Google é válida mas ainda não existe cadastro para ela.</summary>
    public IdentidadeGoogle? CadastroPendente { get; private set; }

    public async Task<UsuarioIdentity?> EntrarAsync(string credencial) {
        var identidade = await ValidarAsync(credencial);
        if (identidade is null) {
            return null;
        }

        var usuario = await ObterUsuarioAsync(identidade);
        if (usuario is null && IsValid) {
            CadastroPendente = identidade;
        }
        return usuario;
    }

    public async Task<UsuarioIdentity?> CadastrarAsync(string credencial, ClienteDTO cliente) {
        var identidade = await ValidarAsync(credencial);
        if (identidade is null) {
            return null;
        }

        var existente = await ObterUsuarioAsync(identidade);
        if (existente is not null || !IsValid) {
            return existente;
        }

        // O e-mail vem sempre do Google, nunca do formulário: é ele que prova quem é o titular
        // e por isso dispensa o e-mail de ativação.
        cliente.Email = identidade.Email;
        var idCliente = await _cadastroCliente.ExecuteAsync(cliente, enviarEmailAtivacao: false);
        if (idCliente == 0) {
            AddNotifications(_cadastroCliente.Notifications);
            return null;
        }

        return await ObterUsuarioAsync(identidade);
    }

    private async Task<IdentidadeGoogle?> ValidarAsync(string credencial) {
        var identidade = await _validador.ValidarAsync(credencial);
        if (identidade is null) {
            AddNotification(UseCaseNotification.Create(
                UseCaseNotificationType.BadRequest, "Não foi possível validar sua conta Google. Tente novamente."));
        }
        return identidade;
    }

    private async Task<UsuarioIdentity?> ObterUsuarioAsync(IdentidadeGoogle identidade) {
        var usuario = await _userManager.FindByLoginAsync(Provedor, identidade.Id);
        var vinculado = usuario is not null;
        usuario ??= await _userManager.FindByEmailAsync(identidade.Email);
        if (usuario is null) {
            return null;
        }

        // Ativo é conferido além do lockout para a inativação não depender só da data de bloqueio.
        var cliente = await _clienteRepository.GetByEmailAsync(usuario.Email ?? "");
        if (cliente is { Ativo: false } || await _userManager.IsLockedOutAsync(usuario)) {
            logger.LogWarning("Login com Google recusado: usuário {UsuarioId} bloqueado.", usuario.Id);
            AddNotification(UseCaseNotification.Create(
                UseCaseNotificationType.Forbid, "Esta conta está bloqueada. Entre em contato conosco."));
            return null;
        }

        return vinculado || await VincularAsync(usuario, identidade) ? usuario : null;
    }

    private async Task<bool> VincularAsync(UsuarioIdentity usuario, IdentidadeGoogle identidade) {
        // O contexto é NoTracking: a busca por e-mail devolve sempre uma instância nova, que o EF
        // recusa a gravar quando o usuário acabou de ser criado na mesma requisição. A busca por
        // id devolve a instância já rastreada.
        usuario = await _userManager.FindByIdAsync(usuario.Id) ?? usuario;

        // O /api/register do Identity é público e aceita senha para um e-mail nunca confirmado.
        // Sem descartar essa senha, quem registrou o e-mail de outra pessoa continuaria com
        // acesso à conta depois que o verdadeiro dono entrasse pelo Google.
        if (!usuario.EmailConfirmed) {
            if (!Sucesso(await _userManager.RemovePasswordAsync(usuario))) {
                return false;
            }
            usuario.EmailConfirmed = true;
            if (!Sucesso(await _userManager.UpdateAsync(usuario))) {
                return false;
            }
        }

        if (!Sucesso(await _userManager.AddLoginAsync(usuario, new UserLoginInfo(Provedor, identidade.Id, Provedor)))) {
            return false;
        }

        logger.LogInformation("Conta Google vinculada ao usuário {UsuarioId}.", usuario.Id);
        return true;
    }

    private bool Sucesso(IdentityResult resultado) {
        foreach (var erro in resultado.Errors) {
            logger.LogWarning("Falha ao vincular conta Google: {Erro}", erro.Description);
            AddNotification(UseCaseNotification.Create(UseCaseNotificationType.Error, erro.Description));
        }
        return resultado.Succeeded;
    }
}
