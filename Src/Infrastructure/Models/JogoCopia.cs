using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ProximoTurnoApi.Infrastructure.Models;

/// <summary>
/// Status de uma cópia. Gravado como número em JOGO_COPIA.STATUS: os valores são explícitos e
/// não podem ser renumerados. O 3 (Indisponivel) nunca foi gravado em cópia e foi removido;
/// a migração RemoveStatusIndisponivel converte para Manutencao qualquer linha que o tivesse.
/// </summary>
public enum StatusJogo : short {
    Disponivel = 0,
    /// <summary>Num pedido ainda não entregue. Só o fluxo de pedidos entra e sai daqui.</summary>
    Reservado = 1,
    /// <summary>Com o cliente. Só o fluxo de pedidos entra e sai daqui.</summary>
    Alugado = 2,
    /// <summary>Cópia excluída. O jogo com todas as cópias assim some do catálogo e do assistente.</summary>
    Desativado = 4,
    /// <summary>Definido pelo admin: não é alugada, mas o jogo segue no catálogo e no assistente de regras.</summary>
    ApenasEmEventos = 5,
    /// <summary>Definido pelo admin: fora do aluguel enquanto é consertada.</summary>
    Manutencao = 6,
}

[Table("JOGO_COPIA")]
public class JogoCopia : BaseModel {
    [Column("ID_JOGO")]
    public int IdJogo { get; set; }
    /// <summary>
    /// Token de concorrência: o EF grava com <c>WHERE ID = @id AND STATUS = @statusLido</c>. Se
    /// outra requisição mudou o status no meio (dois pedidos para a última cópia), nenhuma linha
    /// é atualizada e o SaveChanges lança <see cref="Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException"/>.
    /// <para>
    /// Só funciona com a cópia rastreada (AsTracking). Salvar com Update() uma cópia carregada
    /// sem tracking faz o EF comparar com o status novo e falhar mesmo sem concorrência.
    /// </para>
    /// </summary>
    [Column("STATUS")]
    [ConcurrencyCheck]
    public StatusJogo Status { get; set; }

    /// <summary>Dono da cópia. Null = cópia da loja.</summary>
    [Column("ID_PARCEIRO")]
    public int? IdParceiro { get; set; }

    /// <summary>Percentual de repasse desta cópia. Null = usa o padrão do parceiro.</summary>
    [Column("PERCENTUAL_PARCEIRO", TypeName = "decimal(5,2)")]
    public decimal? PercentualParceiro { get; set; }

    [ForeignKey(nameof(IdParceiro))]
    public Parceiro? Parceiro { get; set; }

    [ForeignKey(nameof(IdJogo))]
    public Jogo? Jogo { get; set; } = null!;
}