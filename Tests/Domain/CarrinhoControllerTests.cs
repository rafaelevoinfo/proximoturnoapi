using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using ProximoTurnoApi.Application.Controllers;
using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Application.UseCases;
using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Infrastructure.Services;
using ProximoTurnoApi.Tests.Fakes;

namespace ProximoTurnoApi.Tests.Domain;

public class CarrinhoControllerTests {
    private static ClaimsPrincipal Logado(string idUsuario, bool admin = false) {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, idUsuario) };
        if (admin) {
            claims.Add(new Claim(ClaimTypes.Role, Roles.Admin));
        }
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"));
    }

    private static CarrinhoController Criar(IReservasCarrinho reservas, ClaimsPrincipal usuario) {
        var copia = PedidoTestFactory.Copia(idCopia: 1, idJogo: 5, idCategoria: 1);
        var useCase = new ReservarJogoCarrinho(new FakeJogoRepository { Copias = { copia } }, reservas, new FakeLogger<ReservarJogoCarrinho>());
        return new CarrinhoController(new FakeLogger<CarrinhoController>(), useCase, reservas) {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = usuario } }
        };
    }

    [Fact]
    public async Task Reservar_Cliente_SeguraACopiaParaEle() {
        var reservas = new ReservasCarrinhoMemoria(TimeProvider.System);

        var resultado = await Criar(reservas, Logado("cliente-a")).Reservar(5);

        var ok = Assert.IsType<OkObjectResult>(resultado);
        Assert.NotNull(Assert.IsType<ApiResultDTO<ReservaCarrinhoDTO>>(ok.Value).Data!.ExpiraEm);
        Assert.Equal(1, reservas.SeguradasPorOutros(5, "cliente-b"));
    }

    [Fact]
    public async Task Reservar_UltimaCopiaComOutroCliente_Devolve409() {
        var reservas = new ReservasCarrinhoMemoria(TimeProvider.System);
        reservas.Reservar("cliente-a", 5, 1);

        var resultado = await Criar(reservas, Logado("cliente-b")).Reservar(5);

        Assert.IsType<ConflictObjectResult>(resultado);
    }

    [Fact]
    public async Task Reservar_Admin_PassaPorCimaENaoSegura() {
        var reservas = new ReservasCarrinhoMemoria(TimeProvider.System);
        reservas.Reservar("cliente-a", 5, 1);

        var resultado = await Criar(reservas, Logado("admin", admin: true)).Reservar(5);

        var ok = Assert.IsType<OkObjectResult>(resultado);
        Assert.Null(Assert.IsType<ApiResultDTO<ReservaCarrinhoDTO>>(ok.Value).Data!.ExpiraEm);
        Assert.Empty(reservas.DoUsuario("admin"));
    }
}
