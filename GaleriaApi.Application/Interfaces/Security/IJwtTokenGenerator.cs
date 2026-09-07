using System.Security.Claims;
using GaleriaApi.Domain.Entities.Auth;

namespace GaleriaApi.Application.Interfaces.Security;

public interface IJwtTokenGenerator
{
    (string token, DateTime expiration) GeneratePreAuthToken(Usuario usuario);
    (string token, DateTime expiration) GenerateToken(Usuario usuario, List<string> roles);
    (string token, DateTime expiration) GenerateToken(Usuario usuario, List<string> roles, int? empresaId, string? empresaNombre, bool soloLectura = false, IReadOnlyCollection<int>? moduloIds = null);
    ClaimsPrincipal? ValidateToken(string token);
}
