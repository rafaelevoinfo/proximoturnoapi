using Microsoft.Extensions.Logging.Abstractions;
using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Application.UseCases;
using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Tests.Fakes;

namespace ProximoTurnoApi.Tests.Domain;

public class ClienteParceiroTests {
    private static FakeParceiroRepository Parceiros() => new() {
        Parceiros = { new Parceiro { Id = 1, Nome = "Ana" }, new Parceiro { Id = 2, Nome = "Bia" } }
    };

    private static (AtualizarCliente useCase, Cliente cliente) MontarAtualizacao(int? parceiroGravado) {
        var cliente = PedidoTestFactory.Cliente();
        cliente.IdParceiro = parceiroGravado;
        var repo = new FakeClienteRepository { Clientes = { cliente } };
        return (new AtualizarCliente(repo, Parceiros(), NullLogger<AtualizarCliente>.Instance), cliente);
    }

    private static ClienteDTO DtoDe(Cliente c, int? idParceiro) => ClienteDTO.FromModel(c) with { IdParceiro = idParceiro, AlterarParceiro = true };

    [Fact]
    public void Cadastro_ToModelNaoCopiaParceiro() {
        var dto = new ClienteDTO { Nome = "x", Email = "x@x", Telefone = "1", Endereco = "r", IdParceiro = 1 };

        Assert.Null(dto.ToModel().IdParceiro);
    }

    [Fact]
    public void FromModel_DevolveParceiro() {
        var c = PedidoTestFactory.Cliente();
        c.IdParceiro = 2;

        Assert.Equal(2, ClienteDTO.FromModel(c).IdParceiro);
    }

    [Fact]
    public async Task Atualizar_SemPermissao_MantemParceiro() {
        var (useCase, cliente) = MontarAtualizacao(1);

        Assert.True(await useCase.ExecuteAsync(DtoDe(cliente, 2)));

        Assert.Equal(1, cliente.IdParceiro);
    }

    [Fact]
    public async Task Atualizar_Admin_TrocaEDesvincula() {
        var (useCase, cliente) = MontarAtualizacao(1);

        Assert.True(await useCase.ExecuteAsync(DtoDe(cliente, 2), podeAlterarParceiro: true));
        Assert.Equal(2, cliente.IdParceiro);

        Assert.True(await useCase.ExecuteAsync(DtoDe(cliente, null), podeAlterarParceiro: true));
        Assert.Null(cliente.IdParceiro);
    }

    [Fact]
    public async Task Atualizar_Admin_ParceiroInexistente_Recusa() {
        var (useCase, cliente) = MontarAtualizacao(null);

        Assert.False(await useCase.ExecuteAsync(DtoDe(cliente, 99), podeAlterarParceiro: true));

        Assert.Contains(useCase.Notifications, n => n.Message == "Parceiro #99 não encontrado.");
        Assert.Null(cliente.IdParceiro);
    }

    [Fact]
    public async Task Atualizar_AdminSemPedirAlteracao_MantemParceiro() {
        var (useCase, cliente) = MontarAtualizacao(1);
        var dto = ClienteDTO.FromModel(cliente) with { IdParceiro = null, AlterarParceiro = false };

        Assert.True(await useCase.ExecuteAsync(dto, podeAlterarParceiro: true));

        Assert.Equal(1, cliente.IdParceiro);
    }
}
