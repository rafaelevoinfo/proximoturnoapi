using ProximoTurnoApi.Domain;

namespace ProximoTurnoApi.Tests.Domain;

public class CalculadoraRepasseTests {
    private static ItemParaRepasse Item(int id, decimal valor, int? parceiro = null, decimal? percentual = null, bool cancelado = false) =>
        new(id, valor, cancelado, parceiro, percentual);

    [Fact]
    public void ExemploDoSpec() {
        var r = CalculadoraRepasse.Calcular([Item(1, 30m, 1, 50m), Item(2, 20m)], 10m);

        var parceiro = r.Single(i => i.IdItem == 1);
        Assert.Equal(6m, parceiro.Desconto);
        Assert.Equal(24m, parceiro.Liquido);
        Assert.Equal(12m, parceiro.Repasse);
        var loja = r.Single(i => i.IdItem == 2);
        Assert.Equal(4m, loja.Desconto);
        Assert.Equal(0m, loja.Repasse);
    }

    [Fact]
    public void SemDesconto_RepasseSobreValorCheio() {
        var r = CalculadoraRepasse.Calcular([Item(1, 40m, 1, 30m)], 0m);

        Assert.Equal(12m, r.Single().Repasse);
        Assert.Equal(0m, r.Single().Desconto);
    }

    [Fact]
    public void DivisaoNaoExata_SomaFecha() {
        var r = CalculadoraRepasse.Calcular([Item(1, 10m, 1, 50m), Item(2, 10m, 1, 50m), Item(3, 10m, 1, 50m)], 10m);

        Assert.Equal(10.00m, r.Sum(i => i.Desconto));
        Assert.All(r, i => Assert.Contains(i.Desconto, new[] { 3.33m, 3.34m }));
    }

    [Fact]
    public void DescontoMaiorQueItens_LimitaAoValor() {
        var r = CalculadoraRepasse.Calcular([Item(1, 20m, 1, 50m)], 28m);

        Assert.Equal(20m, r.Single().Desconto);
        Assert.Equal(0m, r.Single().Liquido);
        Assert.Equal(0m, r.Single().Repasse);
    }

    [Fact]
    public void ItemCancelado_ForaDoRateio() {
        var r = CalculadoraRepasse.Calcular([Item(1, 30m, 1, 50m), Item(2, 20m, cancelado: true)], 10m);

        var unico = Assert.Single(r);
        Assert.Equal(1, unico.IdItem);
        Assert.Equal(10m, unico.Desconto);
        Assert.Equal(10m, unico.Repasse);
    }

    [Fact]
    public void ArredondaRepasse() {
        var r = CalculadoraRepasse.Calcular([Item(1, 33.33m, 1, 33.33m)], 0m);

        Assert.Equal(11.11m, r.Single().Repasse);
    }

    [Fact]
    public void ParceiroSemPercentual_RepasseZero() {
        var r = CalculadoraRepasse.Calcular([Item(1, 30m, 1, null)], 0m);

        Assert.Equal(0m, r.Single().Repasse);
    }

    [Fact]
    public void SemItensAtivos_ListaVazia() {
        Assert.Empty(CalculadoraRepasse.Calcular([Item(1, 30m, cancelado: true)], 5m));
        Assert.Empty(CalculadoraRepasse.Calcular([], 5m));
    }

    [Fact]
    public void ItensDeValorZero_NaoDividePorZero() {
        var r = CalculadoraRepasse.Calcular([Item(1, 0m, 1, 50m)], 5m);

        Assert.Equal(0m, r.Single().Desconto);
        Assert.Equal(0m, r.Single().Repasse);
    }
}
