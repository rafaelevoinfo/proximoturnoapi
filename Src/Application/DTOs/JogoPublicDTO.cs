using ProximoTurnoApi.Domain;
﻿using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Infrastructure.Services;

namespace ProximoTurnoApi.Application.DTOs;

public record JogoPublicDTO {
    protected string _nome = null!;
    public int Id { get; set; }
    public int IdCategoria { get; set; }
    public string Nome { get => _nome; set => _nome = StringUtils.Capitalize(value); }
    public string Descricao { get; set; } = string.Empty;
    public short IdadeMinima { get; set; }
    public short MinimoDeJogadores { get; set; }
    public short MaximoDeJogadores { get; set; }
    public decimal? Complexidade { get; set; }
    public StatusJogo Status { get; set; }
    public TimeOnly? TempoEstimadoDeJogo { get; set; }
    public short? MediaAvaliacoes { get; set; }
    public List<TagDTO>? Tags { get; set; }
    public List<JogoLinkDTO>? Links { get; set; }
    public List<JogoFotoDTO>? Fotos { get; set; }
    /// <summary>No corpo do cadastro/edição: as cópias como ficaram no formulário. Null = não mexer (cliente antigo).</summary>
    public List<CopiaJogoDTO>? Copias { get; set; }

    public static JogoPublicDTO FromModel(Jogo jogo) {
        var result = new JogoPublicDTO {
            Id = jogo.Id,
            IdCategoria = jogo.IdCategoria,
            Nome = jogo.Nome,
            Descricao = jogo.Descricao,
            IdadeMinima = jogo.IdadeMinima,
            MinimoDeJogadores = jogo.MinimoDeJogadores,
            MaximoDeJogadores = jogo.MaximoDeJogadores,
            Complexidade = jogo.Complexidade,
            TempoEstimadoDeJogo = jogo.TempoEstimadoDeJogo,
            Status = StatusJogo.Disponivel,
            Links = jogo.Links?.Select(JogoLinkDTO.FromModel).ToList(),
            Tags = jogo.Tags?.Select(TagDTO.FromModel).ToList(),
            Fotos = jogo.Fotos?.Select(JogoFotoDTO.FromModel).OrderBy(f => f.Ordem).ToList(),
            Copias = jogo.Copias?.Select(CopiaJogoDTO.FromModel).ToList()
        };

        result.Status = StatusDoJogo.Calcular(jogo.Copias) ?? result.Status;
        return result;
    }

    /// <summary>Desconta as cópias seguradas no carrinho de outros usuários: o visitante vê o que de fato pode alugar.</summary>
    public void AplicarReservasCarrinho(IReservasCarrinho reservas, string? idUsuario) {
        var seguradas = reservas.SeguradasPorOutros(Id, idUsuario);
        if (seguradas > 0) {
            var disponiveis = Copias?.Count(c => c.Status == StatusJogo.Disponivel) ?? 0;
            Status = StatusDoJogo.ComReservasDeCarrinho(Status, disponiveis, seguradas);
        }
    }
}
