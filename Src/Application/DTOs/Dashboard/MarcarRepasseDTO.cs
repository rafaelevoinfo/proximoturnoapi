namespace ProximoTurnoApi.Application.DTOs;

/// <param name="ValorEsperado">Total pendente que o admin confirmou na tela.</param>
public record MarcarRepasseDTO(int IdParceiro, DateOnly? DataInicial, DateOnly? DataFinal, decimal ValorEsperado);
