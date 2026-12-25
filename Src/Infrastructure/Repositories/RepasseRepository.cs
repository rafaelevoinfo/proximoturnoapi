using Microsoft.EntityFrameworkCore;
using ProximoTurnoApi.Infrastructure.Models;

namespace ProximoTurnoApi.Infrastructure.Repositories;

public interface IRepasseRepository {
    /// <summary>
    /// Grava data e valor pago nos itens informados que ainda estão pendentes. Se algum já foi
    /// marcado (ou não existe), não grava nada e devolve 0; senão devolve a quantidade marcada.
    /// </summary>
    Task<int> MarcarRepassadosAsync(IReadOnlyDictionary<int, decimal> valorPorItem, DateTime data);
    /// <summary>Com tracking: alterar o retornado e chamar <see cref="SaveAsync"/> grava a alteração.</summary>
    Task<ItemPedido?> GetItemAsync(int idItem);
    Task SaveAsync();
}

public class RepasseRepository(DatabaseContext context) : BaseRepository(context), IRepasseRepository {
    public async Task<int> MarcarRepassadosAsync(IReadOnlyDictionary<int, decimal> valorPorItem, DateTime data) {
        var ids = valorPorItem.Keys.ToList();
        var itens = await _dbContext.Set<ItemPedido>().AsTracking()
            .Where(i => ids.Contains(i.Id) && i.DataRepasse == null)
            .ToListAsync();
        if (itens.Count != valorPorItem.Count) {
            return 0;
        }
        foreach (var item in itens) {
            item.DataRepasse = data;
            item.ValorRepassado = valorPorItem[item.Id];
        }
        await _dbContext.SaveChangesAsync();
        return itens.Count;
    }

    public Task<ItemPedido?> GetItemAsync(int idItem) =>
        _dbContext.Set<ItemPedido>().AsTracking().FirstOrDefaultAsync(i => i.Id == idItem);

    public Task SaveAsync() => _dbContext.SaveChangesAsync();
}
