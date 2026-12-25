using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Application.UseCases;

namespace ProximoTurnoApi.Tests.Domain;

public class ObterRelatorioParceirosTests {
    private static readonly DateTime Dia1 = new(2026, 12, 1, 10, 0, 0);
    private static readonly DateTime Dia2 = new(2026, 12, 2, 10, 0, 0);

    private static ItemPedidoRepasse Item(int id, decimal valor, int? parceiro = null, decimal? pct = null, bool cancelado = false, string jogo = "Azul") =>
        new(id, jogo, valor, cancelado, parceiro, parceiro switch { 1 => "Ana", 2 => "Bia", _ => null }, pct);

    private static PedidoRepasse Pedido(int id, DateTime data, decimal desconto, params ItemPedidoRepasse[] itens) =>
        new(id, data, desconto, [.. itens]);

    [Fact]
    public void ResumoPorParceiro_SomaItens() {
        var r = ObterRelatorioParceiros.Montar([
            Pedido(1, Dia1, 0m, Item(1, 30m, 1, 50m)),
            Pedido(2, Dia2, 0m, Item(2, 20m, 1, 50m), Item(3, 40m, 2, 25m)),
        ], null);

        var ana = r.Parceiros.Single(p => p.IdParceiro == 1);
        Assert.Equal("Ana", ana.NomeParceiro);
        Assert.Equal(2, ana.QuantidadeItens);
        Assert.Equal(50m, ana.ValorBruto);
        Assert.Equal(25m, ana.Repasse);
        var bia = r.Parceiros.Single(p => p.IdParceiro == 2);
        Assert.Equal(10m, bia.Repasse);
        Assert.Equal([1, 2], r.Parceiros.Select(p => p.IdParceiro));
        Assert.Equal(90m, r.TotalBruto);
        Assert.Equal(35m, r.TotalRepasse);
        Assert.Equal(3, r.Itens.Count);
        Assert.Equal(Dia2, r.Itens[0].DataEntrega);
    }

    [Fact]
    public void PedidoMisto_RateiaComItensDaLojaMasSoMostraParceiro() {
        var r = ObterRelatorioParceiros.Montar([
            Pedido(1, Dia1, 10m, Item(1, 30m, 1, 50m), Item(2, 20m)),
        ], null);

        var item = Assert.Single(r.Itens);
        Assert.Equal(1, item.IdPedido);
        Assert.Equal(6m, item.Desconto);
        Assert.Equal(24m, item.ValorLiquido);
        Assert.Equal(50m, item.Percentual);
        Assert.Equal(12m, item.Repasse);
        Assert.Equal(6m, r.TotalDesconto);
    }

    [Fact]
    public void FiltroParceiro_ExcluiOutros() {
        var r = ObterRelatorioParceiros.Montar([
            Pedido(1, Dia1, 0m, Item(1, 30m, 1, 50m), Item(2, 40m, 2, 25m)),
        ], 1);

        Assert.Equal([1], r.Parceiros.Select(p => p.IdParceiro));
        Assert.All(r.Itens, i => Assert.Equal(1, i.IdParceiro));
        Assert.Equal(15m, r.TotalRepasse);
    }

    [Fact]
    public void ItemCancelado_ForaDoRelatorio() {
        var r = ObterRelatorioParceiros.Montar([
            Pedido(1, Dia1, 0m, Item(1, 30m, 1, 50m), Item(2, 20m, 1, 50m, cancelado: true)),
        ], null);

        Assert.Single(r.Itens);
        Assert.Equal(15m, r.TotalRepasse);
    }

    [Fact]
    public void SemPedidos_Zerado() {
        var r = ObterRelatorioParceiros.Montar([], null);

        Assert.Empty(r.Parceiros);
        Assert.Empty(r.Itens);
        Assert.Equal(0m, r.TotalRepasse);
    }

    [Fact]
    public void DtoNaoExpoeDadosDeCliente() {
        var props = typeof(ItemRepasseDTO).GetProperties().Select(p => p.Name)
            .Concat(typeof(RelatorioParceirosDTO).GetProperties().Select(p => p.Name));

        Assert.DoesNotContain(props, n => n.Contains("Cliente", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ItemRepassado_SomaEmRepassadoComValorPago_PendenteSoOsOutros() {
        var pago = new DateTime(2026, 12, 20);
        var r = ObterRelatorioParceiros.Montar([
            Pedido(1, Dia1, 0m, Item(1, 30m, 1, 50m) with { DataRepasse = pago, ValorRepassado = 15m }),
            Pedido(2, Dia2, 0m, Item(2, 20m, 1, 50m)),
        ], null);

        var ana = r.Parceiros.Single();
        Assert.Equal(25m, ana.Repasse);
        Assert.Equal(15m, ana.Repassado);
        Assert.Equal(10m, ana.Pendente);
        Assert.Equal(15m, r.TotalRepassado);
        Assert.Equal(10m, r.TotalPendente);
        var item1 = r.Itens.Single(i => i.IdItem == 1);
        Assert.Equal(pago, item1.DataRepasse);
        Assert.Equal(15m, item1.ValorRepassado);
        Assert.Null(r.Itens.Single(i => i.IdItem == 2).DataRepasse);
    }

    [Fact]
    public void DescontoMudouDepoisDePago_RepassadoMantemValorPago() {
        // Pago 15 quando não havia desconto; hoje o pedido tem R$ 10 de desconto (calculado 10).
        var r = ObterRelatorioParceiros.Montar([
            Pedido(1, Dia1, 10m, Item(1, 30m, 1, 50m) with { DataRepasse = Dia2, ValorRepassado = 15m }),
        ], null);

        var item = Assert.Single(r.Itens);
        Assert.Equal(10m, item.Repasse);
        Assert.Equal(15m, item.ValorRepassado);
        Assert.Equal(15m, r.TotalRepassado);
        Assert.Equal(0m, r.TotalPendente);
    }
}
