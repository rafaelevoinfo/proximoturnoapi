using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Infrastructure.Repositories;

namespace ProximoTurnoApi.Tests.Fakes;

public class FakeParceiroRepository : IParceiroRepository {
    public List<Parceiro> Parceiros { get; } = [];

    public Task<List<Parceiro>> GetAllAsync() => Task.FromResult(Parceiros.OrderBy(p => p.Nome).ToList());
    public Task<Parceiro?> GetByIdAsync(int id) => Task.FromResult(Parceiros.FirstOrDefault(p => p.Id == id));
    public Task<bool> ExistsAsync(int id) => Task.FromResult(Parceiros.Any(p => p.Id == id));

    public Task SaveAsync(Parceiro parceiro) {
        if (parceiro.Id == 0) {
            parceiro.Id = Parceiros.Count == 0 ? 1 : Parceiros.Max(p => p.Id) + 1;
            Parceiros.Add(parceiro);
        }
        return Task.CompletedTask;
    }
}
