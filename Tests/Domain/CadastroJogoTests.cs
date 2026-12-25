using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Application.DTOs.Filtros;
using ProximoTurnoApi.Application.UseCases;
using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Infrastructure.Repositories;
using ProximoTurnoApi.Tests.Fakes;

namespace ProximoTurnoApi.Tests.Domain;

public class CadastroJogoTests {
    private const string MensagemDuplicado = "Já existe um jogo com o mesmo nome.";
    private static readonly FakeParceiroRepository Parceiros = new() { Parceiros = { new Parceiro { Id = 1, Nome = "Ana", PercentualPadrao = 50m } } };

    [Fact]
    public async Task Cadastro_CopiaComParceiroInexistente_Recusa() {
        var jogoRepo = new FakeJogoRepository();
        var useCase = Montar(jogoRepo);
        var jogoDto = NovoJogo("Azul");
        jogoDto.Copias = [new CopiaJogoDTO { Status = StatusJogo.Disponivel, IdParceiro = 99 }];

        var id = await useCase.ExecuteAsync(jogoDto);

        Assert.Equal(0, id);
        Assert.Contains(useCase.Notifications, n => n.Message == "Parceiro #99 não encontrado.");
    }

    [Fact]
    public async Task Cadastro_CopiaComParceiroExistente_Grava() {
        var jogoRepo = new FakeJogoRepository();
        var useCase = Montar(jogoRepo);
        var jogoDto = NovoJogo("Azul");
        jogoDto.Copias = [new CopiaJogoDTO { Status = StatusJogo.Disponivel, IdParceiro = 1, PercentualParceiro = 30m }];

        var id = await useCase.ExecuteAsync(jogoDto);

        Assert.True(useCase.IsValid);
        var copia = Assert.Single(jogoRepo.Salvo!.Copias!);
        Assert.Equal(1, copia.IdParceiro);
        Assert.Equal(30m, copia.PercentualParceiro);
    }

    private static CadastroJogo Montar(FakeJogoRepository jogoRepo) =>
        Montar(jogoRepo, new FakeManualQueue());

    private static CadastroJogo Montar(FakeJogoRepository jogoRepo, FakeManualQueue manualQueue) {
        var tagRepo = new FakeTagRepository();
        return new CadastroJogo(jogoRepo, tagRepo, manualQueue, Parceiros, NullLogger<CadastroJogo>.Instance);
    }

    private static JogoDTO NovoJogo(string nome) => new() {
        Nome = nome,
        Descricao = "Descrição",
        QuantidadeCopias = 1
    };

    private const string UrlManual = "https://cdn.proximoturno.com.br/manuais/azul.pdf";

    [Fact]
    public async Task Cadastro_EnfileiraTodosOsLinksDoJogo() {
        var jogoRepo = new FakeJogoRepository();
        var manualQueue = new FakeManualQueue();
        var jogoDto = NovoJogo("Azul");
        jogoDto.Links = [
            new JogoLinkDTO { Url = UrlManual, Titulo = "Manual", Tipo = TipoLink.Regra },
            new JogoLinkDTO { Url = "https://youtube.com/watch?v=abc", Titulo = "Como jogar", Tipo = TipoLink.Video }
        ];

        await Montar(jogoRepo, manualQueue).ExecuteAsync(jogoDto);

        // Quem filtra por tipo e o SincronizarManual, com o estado do banco: o link que
        // deixa de ser regra tambem precisa passar por la, para perder os vetores.
        Assert.Equal(2, manualQueue.Enfileirados.Count);
        Assert.All(manualQueue.Enfileirados, job => Assert.Equal(99, job.IdJogo));
    }

    [Fact]
    public async Task Cadastro_NaoEnfileira_QuandoJogoNaoTemManual() {
        var jogoRepo = new FakeJogoRepository();
        var manualQueue = new FakeManualQueue();

        await Montar(jogoRepo, manualQueue).ExecuteAsync(NovoJogo("Azul"));

        Assert.Empty(manualQueue.Enfileirados);
    }

    [Fact]
    public async Task Cadastro_NaoEnfileira_QuandoNomeDuplicado() {
        var jogoRepo = new FakeJogoRepository {
            Existentes = { new Jogo { Id = 1, Nome = "Azul", Descricao = "x" } }
        };
        var manualQueue = new FakeManualQueue();
        var jogoDto = NovoJogo("Azul");
        jogoDto.Links = [new JogoLinkDTO { Url = UrlManual, Titulo = "Manual", Tipo = TipoLink.Regra }];

        await Montar(jogoRepo, manualQueue).ExecuteAsync(jogoDto);

        Assert.Empty(manualQueue.Enfileirados);
    }

    [Fact]
    public async Task NaoBloqueia_QuandoNomeEhSubstringDeOutroJogo() {
        // "UNO Stacko" já existe e o filtro LIKE '%uno%' o retorna, mas não é o mesmo jogo.
        var jogoRepo = new FakeJogoRepository {
            Existentes = { new Jogo { Id = 1, Nome = "UNO Stacko", Descricao = "x" } }
        };
        var useCase = Montar(jogoRepo);

        var id = await useCase.ExecuteAsync(NovoJogo("UNO"));

        Assert.True(useCase.IsValid);
        Assert.DoesNotContain(useCase.Notifications, n => n.Message == MensagemDuplicado);
        Assert.NotEqual(0, id);
        Assert.NotNull(jogoRepo.Salvo);
    }

    [Fact]
    public async Task Bloqueia_QuandoNomeExatoJaExiste() {
        var jogoRepo = new FakeJogoRepository {
            Existentes = { new Jogo { Id = 1, Nome = "UNO", Descricao = "x" } }
        };
        var useCase = Montar(jogoRepo);

        var id = await useCase.ExecuteAsync(NovoJogo("UNO"));

        Assert.False(useCase.IsValid);
        Assert.Contains(useCase.Notifications, n => n.Message == MensagemDuplicado);
        Assert.Equal(0, id);
        Assert.Null(jogoRepo.Salvo);
    }

    [Fact]
    public async Task Bloqueia_IgnorandoCaixaEEspacos() {
        var jogoRepo = new FakeJogoRepository {
            Existentes = { new Jogo { Id = 1, Nome = "UNO", Descricao = "x" } }
        };
        var useCase = Montar(jogoRepo);

        var id = await useCase.ExecuteAsync(NovoJogo("  uno  "));

        Assert.False(useCase.IsValid);
        Assert.Contains(useCase.Notifications, n => n.Message == MensagemDuplicado);
        Assert.Equal(0, id);
    }

    [Fact]
    public async Task Cadastro_CriaAsCopiasDoFormularioComOStatusEscolhido() {
        var jogoRepo = new FakeJogoRepository();
        var jogoDto = NovoJogo("Azul");
        jogoDto.Copias = [new CopiaJogoDTO { Status = StatusJogo.Disponivel }, new CopiaJogoDTO { Status = StatusJogo.ApenasEmEventos }];

        Assert.Equal(99, await Montar(jogoRepo).ExecuteAsync(jogoDto));
        Assert.Equal([StatusJogo.Disponivel, StatusJogo.ApenasEmEventos], jogoRepo.Salvo!.Copias!.Select(c => c.Status));
    }

    [Fact]
    public async Task Cadastro_SemListaDeCopias_UsaAQuantidade() {
        var jogoRepo = new FakeJogoRepository();
        var jogoDto = NovoJogo("Azul");
        jogoDto.QuantidadeCopias = 2;

        await Montar(jogoRepo).ExecuteAsync(jogoDto);

        Assert.Equal([StatusJogo.Disponivel, StatusJogo.Disponivel], jogoRepo.Salvo!.Copias!.Select(c => c.Status));
    }

    [Fact]
    public async Task Cadastro_ComListaVaziaDeCopias_Recusa() {
        var jogoRepo = new FakeJogoRepository();
        var jogoDto = NovoJogo("Azul");
        jogoDto.Copias = [];
        var useCase = Montar(jogoRepo);

        Assert.Equal(0, await useCase.ExecuteAsync(jogoDto));
        Assert.Null(jogoRepo.Salvo);
        Assert.Contains("pelo menos uma cópia", useCase.AggregateErrors());
    }

    private class FakeJogoRepository : IJogoRepository {
        public List<Jogo> Existentes { get; set; } = [];
        public Jogo? Salvo { get; private set; }

        // Simula o filtro LIKE '%nome%' do repositório real (match por substring).
        public Task<List<Jogo>> GetAllAsync(FiltroJogoDTO filtro) {
            var resultado = string.IsNullOrEmpty(filtro.Nome)
                ? Existentes
                : Existentes.Where(j => j.Nome != null &&
                    j.Nome.Contains(filtro.Nome, StringComparison.OrdinalIgnoreCase)).ToList();
            return Task.FromResult(resultado.ToList());
        }

        public Task SaveAsync(Jogo jogo, bool commit = true) {
            jogo.Id = 99;
            Salvo = jogo;
            return Task.CompletedTask;
        }

        public Task<List<Jogo>> GetMaisAlugadosAsync() => throw new NotImplementedException();
        public Task<List<Jogo>> GetNovidadesAsync(int quantidade = 3) => throw new NotImplementedException();
        public Task<List<Jogo>> GetAllByIdsAsync(List<int> ids) => throw new NotImplementedException();
        public Task<List<JogoCopia>> GetAllCopiasByIdsAsync(List<int> ids) => throw new NotImplementedException();
        public Task<List<JogoCopia>> GetAllCopiasByIdJogoAsync(int idJogo) => throw new NotImplementedException();
        public Task<Jogo?> GetByIdAsync(int id) => throw new NotImplementedException();
        public Task<Jogo?> GetResumoByIdAsync(int id) => throw new NotImplementedException();
        public Task<List<JogoCopia>> GetCopiasAsync(int id) => throw new NotImplementedException();
        public Task<JogoCopia?> GetCopiaByIdAsync(int id) => throw new NotImplementedException();
        public Task SaveAsync(JogoCopia jogo, bool commit = true) => throw new NotImplementedException();
        public Task<bool> DeleteAsync(int id) => throw new NotImplementedException();
        public Task<bool> ExisteAsync(int id) => throw new NotImplementedException();
        public Task<bool> CopiaExisteAndDisponivel(int id) => throw new NotImplementedException();
        public Task SaveChangesAsync() => Task.CompletedTask;
        public Task StartTransactionAsync() => Task.CompletedTask;
        public Task CommitTransactionAsync() => Task.CompletedTask;
        public Task RollbackTransactionAsync() => Task.CompletedTask;
    }

    private class FakeTagRepository : ITagRepository {
        public Task<List<Tag>> GetAllAsync(FiltroTagDTO? filtro, bool track = false) => Task.FromResult(new List<Tag>());
        public Task<List<Tag>> GetAllAsync(bool track = false) => Task.FromResult(new List<Tag>());
        public Task<Tag?> GetByIdAsync(int id) => throw new NotImplementedException();
        public Task<Tag?> GetByNomeAsync(string nome) => throw new NotImplementedException();
        public Task AddAsync(Tag tag) => throw new NotImplementedException();
        public Task UpdateAsync(Tag tag) => throw new NotImplementedException();
        public Task<bool> DeleteAsync(int id) => throw new NotImplementedException();
    }
}
