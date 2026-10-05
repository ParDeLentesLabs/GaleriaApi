using System.Security.Claims;
using GaleriaApi.Domain.Entities.Auth;

namespace GaleriaApi.Application.Interfaces.Security;

public interface IJwtTokenGenerator
{
    (string token, DateTime expiration) GeneratePreAuthToken(Usuario usuario);
    (string token, DateTime expiration) GenerateToken(Usuario usuario, List<string> roles);

    /// <summary>
    /// Token de acceso. <paramref name="sesionId"/> lo ata a una sesión del servidor (claim «sid») y <paramref name="venceUtc"/>
    /// le pone el mismo límite que tiene esa sesión; sin él, vence a la hora que indica la configuración.
    /// </summary>
    (string token, DateTime expiration) GenerateToken(
        Usuario usuario,
        List<string> roles,
        int? empresaId,
        string? empresaNombre,
        bool soloLectura = false,
        IReadOnlyCollection<int>? moduloIds = null,
        Guid? sesionId = null,
        DateTime? venceUtc = null);

    ClaimsPrincipal? ValidateToken(string token);
}
