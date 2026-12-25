using Microsoft.EntityFrameworkCore;
using ProximoTurnoApi.Infrastructure.Models;

namespace ProximoTurnoApi.Infrastructure.Repositories;

public interface IParceiroRepository {
    Task<List<Parceiro>> GetAllAsync();
    /// <summary>Com tracking: alterar o retornado e chamar <see cref="SaveAsync"/> grava a alteração.</summary>
    Task<Parceiro?> GetByIdAsync(int id);
    Task<bool> ExistsAsync(int id);
    /// <summary>Insere se Id == 0; senão grava as alterações do parceiro rastreado.</summary>
    Task SaveAsync(Parceiro parceiro);
}

public class ParceiroRepository(DatabaseContext context) : BaseRepository(context), IParceiroRepository {
    public Task<List<Parceiro>> GetAllAsync() =>
        _dbContext.Parceiros.AsNoTracking().OrderBy(p => p.Nome).ToListAsync();

    public Task<Parceiro?> GetByIdAsync(int id) =>
        _dbContext.Parceiros.AsTracking().FirstOrDefaultAsync(p => p.Id == id);

    public Task<bool> ExistsAsync(int id) =>
        _dbContext.Parceiros.AnyAsync(p => p.Id == id);

    public Task SaveAsync(Parceiro parceiro) =>
        SaveChangesAsync(_dbContext.Parceiros, parceiro);
}
