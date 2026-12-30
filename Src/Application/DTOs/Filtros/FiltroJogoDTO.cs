using Microsoft.AspNetCore.Mvc;

namespace ProximoTurnoApi.Application.DTOs;

public class FiltroJogoDTO {
    [FromQuery(Name = "nome")]
    public string? Nome { get; set; }
    [FromQuery(Name = "tags")]
    public List<int>? Tags { get; set; }
    /// <summary>Jogos de qualquer uma destas categorias. Vazio: não filtra.</summary>
    [FromQuery(Name = "categorias")]
    public List<int>? Categorias { get; set; }
    [FromQuery(Name = "idade_minima")]
    public short? IdadeMinima { get; set; }
    [FromQuery(Name = "qtde_jogadores")]
    public short? QtdeJogadores { get; set; }
    /// <summary>"mais-alugados" ordena pelo número de aluguéis (desempate por nome); ausente ou outro valor: por nome.</summary>
    [FromQuery(Name = "ordem")]
    public string? Ordem { get; set; }
    [FromQuery(Name = "page")]
    public int? Page { get; set; }
    [FromQuery(Name = "pageSize")]
    public int? PageSize { get; set; }
}
