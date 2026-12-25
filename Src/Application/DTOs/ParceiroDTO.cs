using ProximoTurnoApi.Infrastructure.Models;

namespace ProximoTurnoApi.Application.DTOs;

public record ParceiroDTO {
    public int Id { get; set; }
    public string? Nome { get; set; }
    public string? Telefone { get; set; }
    public string? Email { get; set; }
    public string? ChavePix { get; set; }
    public decimal PercentualPadrao { get; set; }
    public bool Ativo { get; set; } = true;

    public static ParceiroDTO FromModel(Parceiro p) => new() {
        Id = p.Id,
        Nome = p.Nome,
        Telefone = p.Telefone,
        Email = p.Email,
        ChavePix = p.ChavePix,
        PercentualPadrao = p.PercentualPadrao,
        Ativo = p.Ativo,
    };

    public void CopiarPara(Parceiro p) {
        p.Nome = Nome!.Trim();
        p.Telefone = string.IsNullOrWhiteSpace(Telefone) ? null : Telefone.Trim();
        p.Email = string.IsNullOrWhiteSpace(Email) ? null : Email.Trim().ToLowerInvariant();
        p.ChavePix = string.IsNullOrWhiteSpace(ChavePix) ? null : ChavePix.Trim();
        p.PercentualPadrao = Math.Round(PercentualPadrao, 2);
        p.Ativo = Ativo;
    }
}
