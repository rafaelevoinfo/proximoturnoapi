using ProximoTurnoApi.Domain;
using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Infrastructure.Services;
using ProximoTurnoApi.Tests.Fakes;

namespace ProximoTurnoApi.Tests.Domain;

public class PedidoRepasseCongeladoTests {
    private static readonly Parceiro Ana = new() { Id = 5, Nome = "Ana", PercentualPadrao = 50m };

    private static JogoCopia CopiaDaAna(decimal? percentual) {
        var copia = PedidoTestFactory.Copia(1, 10, 1);
        copia.IdParceiro = Ana.Id;
        copia.Parceiro = Ana;
        copia.PercentualParceiro = percentual;
        return copia;
    }

    private static Pedido PedidoCom(JogoCopia copia) =>
        PedidoTestFactory.PedidoPendenteComItem(PedidoTestFactory.Cliente(), copia, idPeriodo: 10, valor: 30m, qtdeDias: 7, idPedido: 1);

    private static ICategoriaPeriodoCache Cache() => new FakeCategoriaPeriodoCache().Adicionar(10, 7, 30m, 1);

    [Fact]
    public void Entregar_CongelaPercentualDaCopia() {
        var pedido = PedidoCom(CopiaDaAna(40m));

        Assert.True(pedido.Entregar(Cache()));

        Assert.Equal(5, pedido.Items[0].IdParceiro);
        Assert.Equal(40m, pedido.Items[0].PercentualParceiro);
    }

    [Fact]
    public void Entregar_SemPercentualNaCopia_UsaPadraoDoParceiro() {
        var pedido = PedidoCom(CopiaDaAna(null));

        pedido.Entregar(Cache());

        Assert.Equal(50m, pedido.Items[0].PercentualParceiro);
    }

    [Fact]
    public void Entregar_CopiaDaLoja_ItemSemParceiro() {
        var pedido = PedidoCom(PedidoTestFactory.Copia(1, 10, 1));

        pedido.Entregar(Cache());

        Assert.Null(pedido.Items[0].IdParceiro);
        Assert.Null(pedido.Items[0].PercentualParceiro);
    }

    [Fact]
    public void MudarPercentualDepois_NaoAlteraItemEntregue() {
        var copia = CopiaDaAna(40m);
        var pedido = PedidoCom(copia);
        pedido.Entregar(Cache());

        copia.PercentualParceiro = 10m;

        Assert.Equal(40m, pedido.Items[0].PercentualParceiro);
    }

    [Fact]
    public void Renovar_CongelaNoItemNovo() {
        var copia = CopiaDaAna(null);
        var pedido = PedidoCom(copia);
        pedido.Entregar(Cache());
        var cache = Cache();
        Assert.True(cache.TryGetPeriodo(10, out var periodo));

        var novo = pedido.Renovar([(pedido.Items[0].Id, periodo!, null)], cache);

        Assert.NotNull(novo);
        Assert.Equal(5, novo!.Items[0].IdParceiro);
        Assert.Equal(50m, novo.Items[0].PercentualParceiro);
    }
}
