using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Application.UseCases;
using ProximoTurnoApi.Domain;
using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Infrastructure.Services;
using ProximoTurnoApi.Tests.Fakes;

namespace ProximoTurnoApi.Tests.Domain;

public class PedidoDescontoManualTests {
    private static Pedido PedidoDe50() =>
        PedidoTestFactory.PedidoPendenteComItem(PedidoTestFactory.Cliente(), PedidoTestFactory.Copia(1, 5, 1), idPeriodo: 10, valor: 50m, qtdeDias: 7, idPedido: 1);

    // ---- Domínio ----

    [Fact]
    public void DefinirDescontoManual_AbateDoTotal() {
        var pedido = PedidoDe50();

        Assert.True(pedido.DefinirDescontoManual(15m));

        Assert.Equal(15m, pedido.DescontoManual);
        Assert.Equal(35m, pedido.ValorTotal);
    }

    [Fact]
    public void DefinirDescontoManual_SomaComCupomENaoSaiComRemoverCupom() {
        var pedido = PedidoDe50();
        pedido.AplicarCupom(idCupom: 1, valorDesconto: 10m);

        pedido.DefinirDescontoManual(15m);
        Assert.Equal(25m, pedido.ValorTotal);

        pedido.RemoverCupom();
        Assert.Equal(15m, pedido.DescontoManual);
        Assert.Equal(35m, pedido.ValorTotal);
    }

    [Fact]
    public void DefinirDescontoManual_ContaATaxaDeEntrega() {
        var pedido = PedidoDe50();
        pedido.DefinirMetodos("pix", "entrega");

        Assert.True(pedido.DefinirDescontoManual(58m));
        Assert.Equal(0m, pedido.ValorTotal);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(50.01)]
    public void DefinirDescontoManual_ValorInvalido_RecusaENaoMuda(decimal valor) {
        var pedido = PedidoDe50();

        Assert.False(pedido.DefinirDescontoManual(valor));

        Assert.Equal(0m, pedido.DescontoManual);
        Assert.Equal(50m, pedido.ValorTotal);
    }

    [Fact]
    public void DefinirDescontoManual_MaiorQueOPedidoComCupom_Recusa() {
        var pedido = PedidoDe50();
        pedido.AplicarCupom(idCupom: 1, valorDesconto: 40m);

        Assert.False(pedido.DefinirDescontoManual(11m));
        Assert.Contains("R$ 10,00", pedido.Notifications.Single().Message);
    }

    // ---- Cadastro ----

    private static (CadastroPedido useCase, FakePedidoRepository repo) Cadastro(bool admin) {
        var cliente = PedidoTestFactory.Cliente(id: 1, email: "cliente@teste.com");
        var copia = PedidoTestFactory.Copia(idCopia: 1, idJogo: 5, idCategoria: 1);
        var repo = new FakePedidoRepository();
        var useCase = new CadastroPedido(repo,
            new FakeJogoRepository { Copias = { copia }, Jogos = { copia.Jogo } },
            new FakeClienteRepository { Clientes = { cliente } },
            new FakeCategoriaPeriodoCache().Adicionar(10, 7, 50m, 1),
            new FakeUserManager(new Usuario { Email = "cliente@teste.com" }, admin),
            new ValidarCupom(null!, null!, null!, new FakeLogger<ValidarCupom>()),
            new FakeContratoQueue(), new FakeNotificationService(), new FakeConfiguracaoLojaRepository(),
            new FakeHostEnvironment(), new ReservasCarrinhoMemoria(TimeProvider.System), new FakeLogger<CadastroPedido>());
        return (useCase, repo);
    }

    private static NovoPedidoDTO NovoPedido(decimal? desconto) => new() {
        IdCliente = 1,
        Items = [new NovoItemPedidoDTO { IdJogo = 5, IdPeriodo = 10 }],
        DescontoManual = desconto,
    };

    [Fact]
    public async Task Cadastro_AdminComDesconto_GravaComTotalAbatido() {
        var (useCase, repo) = Cadastro(admin: true);

        var id = await useCase.ExecuteAsync(new(), NovoPedido(20m));

        Assert.NotEqual(0, id);
        var pedido = repo.Pedidos.Single();
        Assert.Equal(20m, pedido.DescontoManual);
        Assert.Equal(30m, pedido.ValorTotal);
    }

    [Fact]
    public async Task Cadastro_ClienteComDesconto_RecusaComForbid() {
        var (useCase, repo) = Cadastro(admin: false);

        var id = await useCase.ExecuteAsync(new(), NovoPedido(20m));

        Assert.Equal(0, id);
        Assert.Contains(useCase.Notifications, n => n.Type == UseCaseNotificationType.Forbid && n.Message == PedidoUseCaseBasico.MensagemDescontoSoAdmin);
        Assert.Equal(0, repo.SaveCount);
    }

    [Fact]
    public async Task Cadastro_AdminDescontoMaiorQueOPedido_Recusa() {
        var (useCase, repo) = Cadastro(admin: true);

        var id = await useCase.ExecuteAsync(new(), NovoPedido(60m));

        Assert.Equal(0, id);
        Assert.Equal(0, repo.SaveCount);
    }

    // ---- Edição ----

    private static (AtualizarPedido useCase, FakePedidoRepository repo, Pedido pedido) Edicao() {
        var copia = PedidoTestFactory.Copia(idCopia: 1, idJogo: 5, idCategoria: 1);
        var pedido = PedidoTestFactory.PedidoPendenteComItem(PedidoTestFactory.Cliente(id: 1), copia, 10, 50m, 7, idItem: 1, idPedido: 1);
        pedido.DefinirDescontoManual(10m);
        // A edição revalida o item buscando uma cópia Disponível.
        var outra = PedidoTestFactory.Copia(idCopia: 2, idJogo: 5, idCategoria: 1);
        var repo = new FakePedidoRepository { Pedidos = { pedido } };
        var useCase = new AtualizarPedido(repo, new FakeJogoRepository { Copias = { outra }, Jogos = { outra.Jogo } },
            new FakeCategoriaPeriodoCache().Adicionar(10, 7, 50m, 1),
            new ValidarCupom(null!, null!, null!, new FakeLogger<ValidarCupom>()), new FakeContratoQueue(), new FakeLogger<AtualizarPedido>());
        return (useCase, repo, pedido);
    }

    private static NovoPedidoDTO EdicaoDto(decimal? desconto) => new() {
        Id = 1,
        Items = [new NovoItemPedidoDTO { Id = 1, IdJogo = 5, IdCopiaJogo = 1, IdPeriodo = 10 }],
        DescontoManual = desconto,
    };

    [Fact]
    public async Task Edicao_AdminTrocaODesconto() {
        var (useCase, repo, pedido) = Edicao();

        await useCase.ExecuteAsync(SolicitantePedido.Administrador, EdicaoDto(25m));

        Assert.True(useCase.IsValid, useCase.Notifications.FirstOrDefault()?.Message);
        Assert.Equal(25m, pedido.DescontoManual);
        Assert.Equal(25m, pedido.ValorTotal);
        Assert.Equal(1, repo.SaveCount);
    }

    [Fact]
    public async Task Edicao_ClienteSemInformar_MantemODescontoDoAdmin() {
        var (useCase, _, pedido) = Edicao();

        await useCase.ExecuteAsync(SolicitantePedido.DoCliente(1), EdicaoDto(null));

        Assert.True(useCase.IsValid, useCase.Notifications.FirstOrDefault()?.Message);
        Assert.Equal(10m, pedido.DescontoManual);
        Assert.Equal(40m, pedido.ValorTotal);
    }

    [Fact]
    public async Task Edicao_ClienteInformando_Recusa() {
        var (useCase, repo, pedido) = Edicao();

        await useCase.ExecuteAsync(SolicitantePedido.DoCliente(1), EdicaoDto(0m));

        Assert.Contains(useCase.Notifications, n => n.Type == UseCaseNotificationType.Forbid);
        Assert.Equal(10m, pedido.DescontoManual);
        Assert.Equal(0, repo.SaveCount);
    }

    // ---- Renovação ----

    [Fact]
    public async Task Renovacao_AdminComDesconto_NovoPedidoComDesconto() {
        var cache = new FakeCategoriaPeriodoCache().Adicionar(10, 7, 50m, 1);
        var repo = new FakePedidoRepository();
        var copia = PedidoTestFactory.Copia(idCopia: 1, idJogo: 5, idCategoria: 1);
        var original = PedidoTestFactory.PedidoPendenteComItem(PedidoTestFactory.Cliente(id: 1), copia, 10, 50m, 7, idItem: 1, idPedido: 1);
        original.Entregar(cache);
        repo.Pedidos.Add(original);
        var useCase = new RenovarPedido(repo, cache, new ValidarCupom(null!, null!, null!, new FakeLogger<ValidarCupom>()), new FakeContratoQueue(), new FakeLogger<RenovarPedido>());

        await useCase.ExecuteAsync(SolicitantePedido.Administrador, 1,
            new RenovarPedidoDTO { Itens = [new ItemPedidoRenovarDTO { Id = 1 }], MetodoPagamento = "pix", DescontoManual = 5m });

        Assert.True(useCase.IsValid, useCase.Notifications.FirstOrDefault()?.Message);
        var novo = repo.Pedidos.Single(p => p.PedidoOriginal != null);
        Assert.Equal(5m, novo.DescontoManual);
        Assert.Equal(45m, novo.ValorTotal);
    }
}
