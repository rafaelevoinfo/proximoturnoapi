using ProximoTurnoApi.Domain;
using ProximoTurnoApi.Infrastructure.Models;
using static ProximoTurnoApi.Domain.StatusDoJogo;

namespace ProximoTurnoApi.Tests.Domain;

public class StatusCopiaParceiroTests {
    private static List<JogoCopia> Copias(params JogoCopia[] c) => [.. c];

    [Fact]
    public void CopiaExistente_RecebeParceiroEPercentual() {
        var atuais = Copias(new JogoCopia { Id = 1, Status = StatusJogo.Disponivel });

        var erros = SincronizarCopias(atuais, [new CopiaDesejada(1, StatusJogo.Disponivel, 7, 40m)]);

        Assert.Empty(erros);
        Assert.Equal(7, atuais[0].IdParceiro);
        Assert.Equal(40m, atuais[0].PercentualParceiro);
    }

    [Fact]
    public void CopiaAlugada_PodeTrocarDono() {
        var atuais = Copias(new JogoCopia { Id = 1, Status = StatusJogo.Alugado });

        var erros = SincronizarCopias(atuais, [new CopiaDesejada(1, StatusJogo.Alugado, 7, null)]);

        Assert.Empty(erros);
        Assert.Equal(StatusJogo.Alugado, atuais[0].Status);
        Assert.Equal(7, atuais[0].IdParceiro);
    }

    [Fact]
    public void CopiaNova_ComParceiro() {
        var atuais = Copias(new JogoCopia { Id = 1, Status = StatusJogo.Disponivel });

        var erros = SincronizarCopias(atuais, [
            new CopiaDesejada(1, StatusJogo.Disponivel),
            new CopiaDesejada(0, StatusJogo.Disponivel, 3, 25m)
        ]);

        Assert.Empty(erros);
        var nova = atuais.Single(c => c.Id == 0);
        Assert.Equal(3, nova.IdParceiro);
        Assert.Equal(25m, nova.PercentualParceiro);
    }

    [Fact]
    public void PercentualSemParceiro_Recusa() {
        var atuais = Copias(new JogoCopia { Id = 1, Status = StatusJogo.Disponivel });

        var erros = SincronizarCopias(atuais, [new CopiaDesejada(1, StatusJogo.Manutencao, null, 30m)]);

        Assert.Contains("Informe o parceiro da cópia #1 para definir o percentual.", erros);
        Assert.Equal(StatusJogo.Disponivel, atuais[0].Status);
        Assert.Null(atuais[0].PercentualParceiro);
    }

    [Theory]
    [InlineData(101)]
    [InlineData(-0.01)]
    public void PercentualForaDaFaixa_Recusa(decimal percentual) {
        var atuais = Copias(new JogoCopia { Id = 1, Status = StatusJogo.Disponivel });

        var erros = SincronizarCopias(atuais, [
            new CopiaDesejada(1, StatusJogo.Disponivel, 2, percentual),
            new CopiaDesejada(0, StatusJogo.Disponivel, 2, percentual)
        ]);

        Assert.Contains("O percentual da cópia #1 deve estar entre 0 e 100.", erros);
        Assert.Contains("O percentual da cópia nova deve estar entre 0 e 100.", erros);
        Assert.Null(atuais[0].IdParceiro);
        Assert.Single(atuais);
    }

    [Fact]
    public void RemoverParceiro_LimpaDonoEPercentual() {
        var atuais = Copias(new JogoCopia { Id = 1, Status = StatusJogo.Disponivel, IdParceiro = 2, PercentualParceiro = 30m });

        var erros = SincronizarCopias(atuais, [new CopiaDesejada(1, StatusJogo.Disponivel)]);

        Assert.Empty(erros);
        Assert.Null(atuais[0].IdParceiro);
        Assert.Null(atuais[0].PercentualParceiro);
    }
}
