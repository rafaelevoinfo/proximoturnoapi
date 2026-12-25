using Microsoft.Extensions.Logging.Abstractions;
using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Application.UseCases;
using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Tests.Fakes;

namespace ProximoTurnoApi.Tests.Domain;

public class SalvarParceiroTests {
    private static (SalvarParceiro useCase, FakeParceiroRepository repo) Montar() {
        var repo = new FakeParceiroRepository();
        return (new SalvarParceiro(repo, NullLogger<SalvarParceiro>.Instance), repo);
    }

    private static ParceiroDTO Dto(string nome = "Ana Jogos", decimal percentual = 50m, int id = 0) =>
        new() { Id = id, Nome = nome, PercentualPadrao = percentual, Ativo = true };

    [Fact]
    public async Task NomeVazio_Recusa() {
        var (useCase, repo) = Montar();

        var id = await useCase.ExecuteAsync(Dto(nome: "  "));

        Assert.Equal(0, id);
        Assert.False(useCase.IsValid);
        Assert.Empty(repo.Parceiros);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100.01)]
    public async Task PercentualForaDaFaixa_Recusa(decimal percentual) {
        var (useCase, repo) = Montar();

        var id = await useCase.ExecuteAsync(Dto(percentual: percentual));

        Assert.Equal(0, id);
        Assert.Contains(useCase.Notifications, n => n.Message == "O percentual padrão deve estar entre 0 e 100.");
        Assert.Empty(repo.Parceiros);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public async Task PercentualNosLimites_Aceita(decimal percentual) {
        var (useCase, repo) = Montar();

        var id = await useCase.ExecuteAsync(Dto(percentual: percentual));

        Assert.True(id > 0);
        Assert.Equal(percentual, repo.Parceiros.Single().PercentualPadrao);
    }

    [Fact]
    public async Task AtualizarInexistente_Recusa() {
        var (useCase, _) = Montar();

        var id = await useCase.ExecuteAsync(Dto(id: 7));

        Assert.Equal(0, id);
        Assert.Contains(useCase.Notifications, n => n.Message == "Parceiro não encontrado.");
    }

    [Fact]
    public async Task AtualizarExistente_TrocaOsDados() {
        var (useCase, repo) = Montar();
        repo.Parceiros.Add(new Parceiro { Id = 3, Nome = "Velho", PercentualPadrao = 10m });

        var id = await useCase.ExecuteAsync(Dto(nome: "Novo", percentual: 40m, id: 3) with { ChavePix = "pix@x", Ativo = false });

        Assert.Equal(3, id);
        var p = repo.Parceiros.Single();
        Assert.Equal("Novo", p.Nome);
        Assert.Equal(40m, p.PercentualPadrao);
        Assert.Equal("pix@x", p.ChavePix);
        Assert.False(p.Ativo);
    }

    [Theory]
    [InlineData("Telefone", "+55 (11) 98765-4321", "O telefone deve ter no máximo 15 caracteres.")]
    [InlineData("Nome", null, "O nome deve ter no máximo 100 caracteres.")]
    [InlineData("ChavePix", null, "A chave PIX deve ter no máximo 100 caracteres.")]
    [InlineData("Email", null, "O e-mail deve ter no máximo 100 caracteres.")]
    public async Task CampoMaiorQueAColuna_RecusaComMensagem(string campo, string? valor, string mensagem) {
        var (useCase, repo) = Montar();
        valor ??= new string('a', 101);
        var dto = campo switch {
            "Telefone" => Dto() with { Telefone = valor },
            "Nome" => Dto(nome: valor),
            "ChavePix" => Dto() with { ChavePix = valor },
            _ => Dto() with { Email = valor },
        };

        var id = await useCase.ExecuteAsync(dto);

        Assert.Equal(0, id);
        Assert.Contains(useCase.Notifications, n => n.Message == mensagem);
        Assert.Empty(repo.Parceiros);
    }
}
