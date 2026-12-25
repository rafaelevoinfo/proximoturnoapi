using ProximoTurnoApi.Infrastructure.Models;

namespace ProximoTurnoApi.Application.DTOs;

public record CopiaJogoDTO {
    public int Id { get; set; }
    public StatusJogo Status { get; set; }
    /// <summary>Dono da cópia; null = da loja.</summary>
    public int? IdParceiro { get; set; }
    /// <summary>Percentual de repasse da cópia; null = padrão do parceiro.</summary>
    public decimal? PercentualParceiro { get; set; }
    /// <summary>Só leitura: preenchido quando o parceiro foi carregado.</summary>
    public string? NomeParceiro { get; set; }

    public static CopiaJogoDTO FromModel(JogoCopia copia) {
        return new CopiaJogoDTO() {
            Id = copia.Id,
            Status = copia.Status,
            IdParceiro = copia.IdParceiro,
            PercentualParceiro = copia.PercentualParceiro,
            NomeParceiro = copia.Parceiro?.Nome,
        };
    }

    public JogoCopia ToModel() {
        return new JogoCopia() {
            Id = Id,
            Status = Status,
            IdParceiro = IdParceiro,
            PercentualParceiro = IdParceiro is null ? null : PercentualParceiro,
        };
    }
}
