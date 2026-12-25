using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Infrastructure.Repositories;

namespace ProximoTurnoApi.Tests.Fakes;

public class FakeRepasseRepository : IRepasseRepository {
    public List<ItemPedido> Itens { get; } = [];
    public IReadOnlyDictionary<int, decimal>? Marcados { get; private set; }
    public DateTime? DataMarcacao { get; private set; }
    /// <summary>Simula outra aba que marcou antes: o repositório não acha todos os pendentes.</summary>
    public bool SimularConcorrencia { get; set; }
    public int Salvamentos { get; private set; }

    public Task<int> MarcarRepassadosAsync(IReadOnlyDictionary<int, decimal> valorPorItem, DateTime data) {
        if (SimularConcorrencia) {
            return Task.FromResult(0);
        }
        Marcados = valorPorItem;
        DataMarcacao = data;
        return Task.FromResult(valorPorItem.Count);
    }

    public Task<ItemPedido?> GetItemAsync(int idItem) => Task.FromResult(Itens.FirstOrDefault(i => i.Id == idItem));

    public Task SaveAsync() {
        Salvamentos++;
        return Task.CompletedTask;
    }
}
