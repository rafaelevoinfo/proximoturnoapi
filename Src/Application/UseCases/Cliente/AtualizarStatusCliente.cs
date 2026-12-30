using System.Security.Claims;
using Flunt.Notifications;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Infrastructure.Repositories;

namespace ProximoTurnoApi.Application.UseCases;

public class AtualizarStatusCliente(IClienteRepository _repository, UserManager<Usuario> _userManager, ILogger<AtualizarStatusCliente> logger) : UseCaseBasico {
    /// <summary>
    /// Fim do bloqueio de cliente inativo. O driver do MySQL lê o DateTimeOffset só com os dois
    /// últimos dígitos do ano, e o .NET entende de 50 a 99 como 19xx: 2126 voltava como 2026 e o
    /// bloqueio já nascia vencido. 2049 é o último ano lido corretamente.
    /// </summary>
    public static readonly DateTimeOffset FimBloqueio = new(2049, 12, 31, 0, 0, 0, TimeSpan.Zero);

    public async Task<bool> ExecuteAsync(int id, bool ativo, ClaimsPrincipal user) {
        logger.LogInformation("Iniciando alteração de status do cliente ID {ClienteId} para Ativo = {Ativo}.", id, ativo);
        var cliente = await _repository.GetByIdAsync(id);
        if (cliente == null) {
            logger.LogWarning("Falha ao alterar status: Cliente ID {ClienteId} não encontrado.", id);
            AddNotification(UseCaseNotification.Create(UseCaseNotificationType.Error, $"Cliente de id {id} não encontrado."));
            return false;
        }

        // Invariante da decisão 2 da spec: DataAnonimizacao != null implica Ativo == false.
        // Este é o único caminho de escrita em Cliente.Ativo, então é aqui que a invariante se
        // defende. Recusa nos dois sentidos: "reativar" ressuscitaria uma conta excluída (e o
        // botão de exclusão LGPD, escondido por DataAnonimizacao, não voltaria para corrigir),
        // e "inativar" uma conta já excluída não é operação nenhuma.
        if (cliente.DataAnonimizacao is not null) {
            logger.LogWarning("Falha ao alterar status: o cliente ID {ClienteId} tem a conta excluída.", id);
            AddNotification(UseCaseNotification.Create(UseCaseNotificationType.Error, "Não é possível alterar o status de uma conta excluída."));
            return false;
        }

        var usuarioCliente = await _userManager.FindByEmailAsync(cliente.Email);
        if (!ativo && usuarioCliente != null && await _userManager.IsInRoleAsync(usuarioCliente, Roles.Admin)) {
            logger.LogWarning("Tentativa de inativar o cliente ID {ClienteId} ({Email}), que é um administrador.", id, cliente.Email);
            AddNotification(UseCaseNotification.Create(UseCaseNotificationType.Error, "Não é possível inativar um administrador."));
            return false;
        }

        await _repository.StartTransactionAsync();
        try {
            cliente.Ativo = ativo;
            await _repository.UpdateAsync(cliente);

            var usuarioLogado = await _userManager.GetUserAsync(user);
            if (usuarioLogado != null) {
                var isAdmin = await _userManager.IsInRoleAsync(usuarioLogado, Roles.Admin);
                if (!isAdmin && usuarioLogado.Email != cliente.Email) {
                    logger.LogWarning("Usuário logado tentou alterar o status de outro cliente.");
                    AddNotification(UseCaseNotification.Create(UseCaseNotificationType.Error, "Você não tem permissão para alterar o status deste cliente."));
                    await _repository.RollbackTransactionAsync();
                    return false;
                }
            }

            // Bloqueia/desbloqueia o login do cliente via o mecanismo nativo de lockout do Identity,
            // já que "Ativo" no Cliente não é consultado pela autenticação.
            if (usuarioCliente != null) {
                await _userManager.SetLockoutEnabledAsync(usuarioCliente, true);
                var lockoutEnd = ativo ? (DateTimeOffset?)null : FimBloqueio;
                var lockoutResult = await _userManager.SetLockoutEndDateAsync(usuarioCliente, lockoutEnd);
                if (!lockoutResult.Succeeded) {
                    logger.LogWarning("Falha ao atualizar bloqueio de acesso do cliente {Email}: {Errors}", cliente.Email, string.Join(", ", lockoutResult.Errors.Select(e => e.Description)));
                    foreach (var error in lockoutResult.Errors) {
                        AddNotification(UseCaseNotification.Create(UseCaseNotificationType.Error, error.Description));
                    }
                    await _repository.RollbackTransactionAsync();
                    return false;
                }
            }

            logger.LogInformation("Cliente ID {ClienteId} atualizado com status Ativo = {Ativo} com sucesso.", id, ativo);

            await _repository.CommitTransactionAsync();
            return true;
        } catch (Exception ex) {
            await _repository.RollbackTransactionAsync();
            logger.LogError(ex, "Erro fatal ao alterar status do cliente ID {ClienteId}.", id);
            throw;
        }
    }
}
