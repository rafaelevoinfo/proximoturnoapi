using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Application.UseCases;
using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Infrastructure.Repositories;

namespace ProximoTurnoApi.Application.Controllers;

/// <summary>
/// Repasse aos parceiros. O admin vê todos (ou filtra por id_parceiro); o usuário cujo cliente
/// está vinculado a um parceiro vê só o dele, ignorando id_parceiro; os demais recebem 403.
/// </summary>
[Route("api/relatorios/parceiros")]
[ApiController]
[Authorize]
public class RepassesController(ILogger<RepassesController> logger, UserManager<Usuario> _userManager, IClienteRepository _clienteRepository, ObterRelatorioParceiros _obterRelatorio) : ControllerBasico(logger) {

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] DateOnly? data_inicial, [FromQuery] DateOnly? data_final, [FromQuery] int? id_parceiro) {
        return await EncapsulateRequestAsync(async () => {
            var isAdmin = User.IsInRole(Roles.Admin);
            int? idParceiroDoUsuario = null;
            if (!isAdmin) {
                var user = await _userManager.GetUserAsync(User);
                var cliente = user?.Email is null ? null : await _clienteRepository.GetByEmailAsync(user.Email);
                idParceiroDoUsuario = cliente?.IdParceiro;
            }

            var acesso = AcessoRepasse.Resolver(isAdmin, idParceiroDoUsuario, id_parceiro);
            if (!acesso.Permitido) {
                _logger.LogWarning("Usuário sem parceiro vinculado tentou ver o repasse.");
                return Forbid();
            }
            var relatorio = await _obterRelatorio.ExecuteAsync(data_inicial, data_final, acesso.Filtro);
            return Ok(ApiResultDTO<RelatorioParceirosDTO>.CreateSuccessResult(relatorio, "Relatório de repasse obtido com sucesso"));
        });
    }
}

/// <param name="Filtro">Parceiro a filtrar; null = todos (só admin).</param>
public readonly record struct AcessoRepasse(bool Permitido, int? Filtro) {
    public static AcessoRepasse Resolver(bool isAdmin, int? idParceiroDoUsuario, int? idParceiroPedido) {
        if (isAdmin) {
            return new(true, idParceiroPedido);
        }
        return idParceiroDoUsuario is int id ? new(true, id) : new(false, null);
    }
}
