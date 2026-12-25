using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ProximoTurnoApi.Infrastructure.Models;

/// <summary>
/// Dono de cópias deixadas na loja para aluguel. Recebe um percentual do valor alugado de cada
/// cópia dele (o da cópia, se informado; senão este padrão).
/// </summary>
[Table("PARCEIRO")]
public class Parceiro : BaseModel {
    [Column("NOME"), MaxLength(100)]
    public string Nome { get; set; } = null!;

    [Column("TELEFONE"), MaxLength(15)]
    public string? Telefone { get; set; }

    [Column("EMAIL"), MaxLength(100)]
    public string? Email { get; set; }

    [Column("CHAVE_PIX"), MaxLength(100)]
    public string? ChavePix { get; set; }

    [Column("PERCENTUAL_PADRAO", TypeName = "decimal(5,2)")]
    public decimal PercentualPadrao { get; set; }

    [Column("ATIVO")]
    public bool Ativo { get; set; } = true;
}
