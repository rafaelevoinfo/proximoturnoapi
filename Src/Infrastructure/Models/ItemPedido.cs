using System.ComponentModel.DataAnnotations.Schema;
using ProximoTurnoApi.Domain;

namespace ProximoTurnoApi.Infrastructure.Models;

[Table("PEDIDO_ITEM")]
public class ItemPedido : BaseModel {
    [Column("ID_PEDIDO")]
    public int IdPedido { get; set; }
    [Column("ID_JOGO_COPIA")]
    public int IdJogoCopia { get; set; }
    public JogoCopia JogoCopia { get; set; } = null!;

    [Column("VALOR")]
    public decimal Valor { get; set; }

    [Column("ID_PERIODO")]
    public int IdPeriodo { get; set; }

    [Column("DATA_DEVOLUCAO")]
    public DateTime DataDevolucao { get; set; }

    /// <summary>
    /// Dono da cópia no momento da entrega, congelado junto com <see cref="PercentualParceiro"/>
    /// para que mudanças posteriores no cadastro não alterem repasses passados. Null = da loja.
    /// </summary>
    [Column("ID_PARCEIRO")]
    public int? IdParceiro { get; set; }

    [Column("PERCENTUAL_PARCEIRO", TypeName = "decimal(5,2)")]
    public decimal? PercentualParceiro { get; set; }

    [ForeignKey(nameof(IdParceiro))]
    public Parceiro? Parceiro { get; set; }

    /// <summary>
    /// Quando o admin marcou o repasse deste item como pago. Null = pendente.
    /// Vem junto com <see cref="ValorRepassado"/>, o valor efetivamente pago, que não muda se o
    /// pedido for alterado depois.
    /// </summary>
    [Column("DATA_REPASSE")]
    public DateTime? DataRepasse { get; set; }

    [Column("VALOR_REPASSADO", TypeName = "decimal(10,2)")]
    public decimal? ValorRepassado { get; set; }

    [Column("STATUS")]
    public StatusPedido Status { get; set; }

    /// <summary>
    /// Quando o cliente recebeu o lembrete de devolução deste item. Evita repetir o aviso no
    /// mesmo dia se a API reiniciar; uma data de devolução alterada depois volta a ser avisada.
    /// </summary>
    [Column("DATA_LEMBRETE_DEVOLUCAO")]
    public DateTime? DataLembreteDevolucao { get; set; }

    /// <summary>
    /// Quando este item entrou no último resumo de pedidos atrasados enviado aos admins. Evita
    /// repetir o resumo no mesmo dia se a API reiniciar; no dia seguinte o item volta a entrar.
    /// </summary>
    [Column("DATA_ALERTA_ATRASO")]
    public DateTime? DataAlertaAtraso { get; set; }
}
