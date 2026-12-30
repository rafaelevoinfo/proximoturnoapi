using Microsoft.EntityFrameworkCore;

namespace ProximoTurnoApi.Infrastructure.Repositories;

public interface ILoginExternoRepository {
    /// <summary>Ids dos usuários que entram por um provedor externo (Google), com ou sem senha.</summary>
    Task<HashSet<string>> ObterIdsUsuariosAsync();
}

public class LoginExternoRepository(DatabaseContext context) : ILoginExternoRepository {
    public async Task<HashSet<string>> ObterIdsUsuariosAsync() =>
        [.. await context.UserLogins.Select(l => l.UserId).ToListAsync()];
}
