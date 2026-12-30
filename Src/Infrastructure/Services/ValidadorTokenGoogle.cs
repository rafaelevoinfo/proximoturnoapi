using Google.Apis.Auth;

namespace ProximoTurnoApi.Infrastructure.Services;

/// <param name="Id">Identificador permanente da conta Google (claim "sub"); o e-mail pode mudar, ele não.</param>
public record IdentidadeGoogle(string Id, string Email, string? Nome);

public interface IValidadorTokenGoogle {
    /// <summary>Devolve null quando o token é inválido, expirou, é de outro app ou traz e-mail não verificado.</summary>
    Task<IdentidadeGoogle?> ValidarAsync(string credencial);
}

public class ValidadorTokenGoogle(IConfiguration configuration, ILogger<ValidadorTokenGoogle> logger) : IValidadorTokenGoogle {
    public async Task<IdentidadeGoogle?> ValidarAsync(string credencial) {
        // Sem audiência a biblioteca aceitaria tokens emitidos para qualquer outro site.
        var clientId = configuration["GOOGLE_CLIENT_ID"];
        if (string.IsNullOrWhiteSpace(clientId)) {
            throw new InvalidOperationException("O login com Google não está configurado.");
        }

        try {
            var payload = await GoogleJsonWebSignature.ValidateAsync(credencial, new GoogleJsonWebSignature.ValidationSettings {
                Audience = [clientId],
                IssuedAtClockTolerance = TimeSpan.FromMinutes(1),
            });

            if (!payload.EmailVerified || string.IsNullOrEmpty(payload.Email)) {
                logger.LogWarning("Login com Google recusado: e-mail não verificado.");
                return null;
            }

            return new IdentidadeGoogle(payload.Subject, payload.Email.ToLowerInvariant(), payload.Name);
        } catch (InvalidJwtException ex) {
            logger.LogWarning(ex, "Token do Google inválido.");
            return null;
        }
    }
}
