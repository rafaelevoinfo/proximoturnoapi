using ProximoTurnoApi.Application.Controllers;

namespace ProximoTurnoApi.Tests.Domain;

public class AcessoRepasseTests {
    [Fact]
    public void Admin_SemFiltro_VeTodos() {
        var a = AcessoRepasse.Resolver(isAdmin: true, idParceiroDoUsuario: null, idParceiroPedido: null);
        Assert.True(a.Permitido);
        Assert.Null(a.Filtro);
    }

    [Fact]
    public void Admin_ComFiltro_UsaOFiltro() {
        var a = AcessoRepasse.Resolver(true, null, 3);
        Assert.True(a.Permitido);
        Assert.Equal(3, a.Filtro);
    }

    [Fact]
    public void Parceiro_VeSoOSeu_IgnorandoOPedido() {
        var a = AcessoRepasse.Resolver(false, 5, 3);
        Assert.True(a.Permitido);
        Assert.Equal(5, a.Filtro);
    }

    [Fact]
    public void ClienteSemParceiro_Negado() {
        Assert.False(AcessoRepasse.Resolver(false, null, null).Permitido);
        Assert.False(AcessoRepasse.Resolver(false, null, 3).Permitido);
    }
}
