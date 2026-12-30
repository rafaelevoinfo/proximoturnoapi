using System.ComponentModel.DataAnnotations;

namespace ProximoTurnoApi.Application.DTOs;

/// <param name="Credencial">ID token devolvido pelo botão "Continuar com o Google".</param>
public record LoginGoogleRequestDTO([Required] string Credencial);

public record CadastroGoogleRequestDTO([Required] string Credencial, [Required] ClienteDTO Cliente);

/// <summary>Dados para preencher o cadastro de quem entrou com Google e ainda não é cliente.</summary>
public record CadastroPendenteGoogleDTO(string Email, string? Nome);
