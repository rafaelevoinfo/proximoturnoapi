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
        // UPDATE condicional (só se ainda pendente) numa transação: o MySQL trava as linhas, então de
        // duas marcações simultâneas a segunda vê os itens já marcados, afeta menos linhas e é desfeita.
        // Ler e depois gravar (sem trava) deixava as duas passarem.
        await using var transacao = await _dbContext.Database.BeginTransactionAsync();
        foreach (var (idItem, valor) in valorPorItem) {
            var linhas = await _dbContext.Set<ItemPedido>()
                .Where(i => i.Id == idItem && i.DataRepasse == null)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(i => i.DataRepasse, data)
                    .SetProperty(i => i.ValorRepassado, valor));
            if (linhas != 1) {
                await transacao.RollbackAsync();
                return 0;
            }
        }
        await transacao.CommitAsync();
        return valorPorItem.Count;
    }

    public Task<ItemPedido?> GetItemAsync(int idItem) =>
        _dbContext.Set<ItemPedido>().AsTracking().FirstOrDefaultAsync(i => i.Id == idItem);

    public Task SaveAsync() => _dbContext.SaveChangesAsync();
}
