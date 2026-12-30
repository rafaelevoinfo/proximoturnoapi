using Microsoft.EntityFrameworkCore;
using ProximoTurnoApi.Domain;
using ProximoTurnoApi.Infrastructure.Repositories;
using Xunit;

namespace ProximoTurnoApi.Tests.Domain;

// Compila no provider MySQL sem banco (ToQueryString), como em ChatRegrasRepositorySqlTests.
public class OrdemCatalogoTests {

    private static DatabaseContext NovoContexto() => new(new DbContextOptionsBuilder<DatabaseContext>()
        .UseMySQL("server=localhost;database=teste;user=teste;password=teste")
        .Options);

    private static string OrderBy(string sql) => sql[sql.LastIndexOf("ORDER BY", StringComparison.Ordinal)..];

    [Fact]
    public void MaisAlugados_OrdenaPelaContagemEDesempataPorNomeEId() {
        using var db = NovoContexto();

        var sql = JogoRepository.Ordenar(db.Jogos, db, JogoRepository.OrdemMaisAlugados).ToQueryString();

        Assert.Contains("PEDIDO_ITEM", sql);
        Assert.Contains("COUNT(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"{(short)StatusPedido.Entregue}", sql);
        Assert.Contains($"{(short)StatusPedido.Devolvido}", sql);
        var ordem = OrderBy(sql);
        var desc = ordem.IndexOf("DESC", StringComparison.Ordinal);
        var nome = ordem.IndexOf("`NOME`", StringComparison.Ordinal);
        var id = ordem.IndexOf("`ID`", nome + 1, StringComparison.Ordinal);
        Assert.True(desc > 0 && nome > desc && id > nome, ordem);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("qualquer-coisa")]
    public void SemOrdemOuDesconhecida_OrdenaPorNome(string? ordem) {
        using var db = NovoContexto();

        var sql = JogoRepository.Ordenar(db.Jogos, db, ordem).ToQueryString();

        Assert.DoesNotContain("PEDIDO_ITEM", sql);
        Assert.StartsWith("ORDER BY `j`.`NOME`", OrderBy(sql));
    }
}
