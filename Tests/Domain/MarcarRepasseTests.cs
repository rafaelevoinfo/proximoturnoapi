using Microsoft.Extensions.Logging.Abstractions;
using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Application.UseCases;
using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Tests.Fakes;

namespace ProximoTurnoApi.Tests.Domain;

public class MarcarRepasseTests {
    private const string ValoresMudaram = "Os valores mudaram desde a confirmação. Atualize a tela e confira de novo.";
    private static readonly DateTime Dia1 = new(2026, 12, 1, 10, 0, 0);

    private static ItemPedidoRepasse Item(int id, decimal valor, int parceiro, decimal pct, DateTime? pago = null) =>
        new(id, "Azul", valor, false, parceiro, parceiro == 1 ? "Ana" : "Bia", pct, pago, pago is null ? null : valor * pct / 100m);

    /// <summary>Ana: itens 1 (repasse 15) e 2 (repasse 10) pendentes, item 3 já pago. Bia: item 4 pendente.</summary>
    private static RelatorioParceirosDTO Relatorio(params ItemPedidoRepasse[] itens) =>
        ObterRelatorioParceiros.Montar([new PedidoRepasse(1, Dia1, 0m, [.. itens])], null);

    private static RelatorioParceirosDTO RelatorioPadrao() => Relatorio(
        Item(1, 30m, 1, 50m), Item(2, 20m, 1, 50m), Item(3, 40m, 1, 50m, pago: Dia1), Item(4, 40m, 2, 25m));

    private static (MarcarRepasse useCase, FakeRepasseRepository repo) Montar() {
        var repo = new FakeRepasseRepository();
        return (new MarcarRepasse(repo, NullLogger<MarcarRepasse>.Instance), repo);
    }

    [Fact]
    public async Task Marcar_GravaSoPendentesDoParceiro_ComValorCalculado() {
        var (useCase, repo) = Montar();

        var quantidade = await useCase.ExecuteAsync(RelatorioPadrao(), 1, 25m);

        Assert.Equal(2, quantidade);
        Assert.True(useCase.IsValid);
        Assert.Equal(new Dictionary<int, decimal> { [1] = 15m, [2] = 10m }, repo.Marcados);
        Assert.Equal(DateTime.Today, repo.DataMarcacao!.Value.Date);
    }

    [Fact]
    public async Task Marcar_IncluiItemComRepasseZero() {
        var (useCase, repo) = Montar();

        var quantidade = await useCase.ExecuteAsync(Relatorio(Item(1, 30m, 1, 0m)), 1, 0m);

        Assert.Equal(1, quantidade);
        Assert.Equal(new Dictionary<int, decimal> { [1] = 0m }, repo.Marcados);
    }

    [Fact]
    public async Task Marcar_ValorEsperadoDiferente_NaoGrava() {
        var (useCase, repo) = Montar();

        var quantidade = await useCase.ExecuteAsync(RelatorioPadrao(), 1, 20m);

        Assert.Equal(0, quantidade);
        Assert.Contains(useCase.Notifications, n => n.Message == ValoresMudaram);
        Assert.Null(repo.Marcados);
    }

    [Fact]
    public async Task Marcar_SemPendentes_Recusa() {
        var (useCase, repo) = Montar();

        var quantidade = await useCase.ExecuteAsync(Relatorio(Item(3, 40m, 1, 50m, pago: Dia1)), 1, 0m);

        Assert.Equal(0, quantidade);
        Assert.Contains(useCase.Notifications, n => n.Message == "Nenhum repasse pendente para este parceiro no período.");
        Assert.Null(repo.Marcados);
    }

    [Fact]
    public async Task Marcar_RepositorioNaoMarcouTodos_Recusa() {
        var (useCase, repo) = Montar();
        repo.SimularConcorrencia = true;

        var quantidade = await useCase.ExecuteAsync(RelatorioPadrao(), 1, 25m);

        Assert.Equal(0, quantidade);
        Assert.Contains(useCase.Notifications, n => n.Message == ValoresMudaram);
    }

    private static (DesfazerRepasse useCase, FakeRepasseRepository repo) MontarDesfazer(params ItemPedido[] itens) {
        var repo = new FakeRepasseRepository();
        repo.Itens.AddRange(itens);
        return (new DesfazerRepasse(repo, NullLogger<DesfazerRepasse>.Instance), repo);
    }

    [Fact]
    public async Task Desfazer_LimpaDataEValor() {
        var item = new ItemPedido { Id = 7, DataRepasse = Dia1, ValorRepassado = 15m };
        var (useCase, repo) = MontarDesfazer(item);

        Assert.True(await useCase.ExecuteAsync(7));

        Assert.Null(item.DataRepasse);
        Assert.Null(item.ValorRepassado);
        Assert.Equal(1, repo.Salvamentos);
    }

    [Fact]
    public async Task Desfazer_ItemInexistente_Recusa() {
        var (useCase, repo) = MontarDesfazer();

        Assert.False(await useCase.ExecuteAsync(7));

        Assert.Contains(useCase.Notifications, n => n.Message == "Item não encontrado.");
        Assert.Equal(0, repo.Salvamentos);
    }

    [Fact]
    public async Task Desfazer_ItemNaoRepassado_Recusa() {
        var (useCase, repo) = MontarDesfazer(new ItemPedido { Id = 7 });

        Assert.False(await useCase.ExecuteAsync(7));

        Assert.Contains(useCase.Notifications, n => n.Message == "Este item não está marcado como repassado.");
        Assert.Equal(0, repo.Salvamentos);
    }
}
