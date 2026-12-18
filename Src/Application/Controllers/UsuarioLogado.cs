using System.Security.Claims;
using ProximoTurnoApi.Infrastructure.Models;

namespace ProximoTurnoApi.Application.Controllers;

/// <summary>Quem fez a requisição, lido do token (sem ir ao banco).</summary>
public static class UsuarioLogado {
    /// <summary>Id do usuário no Identity, ou null para visitante.</summary>
    public static string? Id(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true ? user.FindFirstValue(ClaimTypes.NameIdentifier) : null;

    public static bool Admin(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true && user.IsInRole(Roles.Admin);
}
