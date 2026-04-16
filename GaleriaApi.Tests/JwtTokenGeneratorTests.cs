using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;
using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Infrastructure.Security;
using Xunit;

namespace GaleriaApi.Tests;

public sealed class JwtTokenGeneratorTests
{
    private static readonly Usuario UsuarioBase = new()
    {
        UsuarioId = 10,
        Nombre = "Juan",
        Email = "juan@ejemplo.com",
        NombreUsuario = "juan"
    };

    [Fact]
    public void GeneratePreAuthToken_ShouldContainPreAuthClaim()
    {
        var generator = CreateGenerator();

        var (token, _) = generator.GeneratePreAuthToken(UsuarioBase);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);

        Assert.Equal("pre_auth", jwt.Claims.FirstOrDefault(c => c.Type == "token_type")?.Value);
        Assert.Equal("10", GetClaimValue(jwt, ClaimTypes.NameIdentifier, JwtRegisteredClaimNames.Sub, "nameid"));
    }

    [Fact]
    public void GenerateAccessToken_ShouldContainRoleAndEmpresaClaims()
    {
        var generator = CreateGenerator();

        var (token, _) = generator.GenerateToken(
            UsuarioBase,
            ["Admin", "Operador"],
            empresaId: 25,
            empresaNombre: "Galeria Centro");

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);

        Assert.Equal("access", jwt.Claims.FirstOrDefault(c => c.Type == "token_type")?.Value);
        Assert.Equal("25", jwt.Claims.FirstOrDefault(c => c.Type == "empresa_id")?.Value);
        Assert.Equal("Galeria Centro", jwt.Claims.FirstOrDefault(c => c.Type == "empresa_nombre")?.Value);

        var roles = jwt.Claims
            .Where(c => c.Type == ClaimTypes.Role || c.Type == "role" || c.Type == "roles")
            .Select(x => x.Value)
            .ToList();
        Assert.Contains("Admin", roles);
        Assert.Contains("Operador", roles);
    }

    private static string? GetClaimValue(JwtSecurityToken token, params string[] claimTypes)
    {
        foreach (var claimType in claimTypes)
        {
            var value = token.Claims.FirstOrDefault(c => c.Type == claimType)?.Value;
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return null;
    }

    private static JwtTokenGenerator CreateGenerator()
    {
        return new JwtTokenGenerator(
            secretKey: "TEST_SECRET_KEY_MIN_64_CHARS_ABCDEFGHIJKLMNOPQRSTUVWXYZ_1234567890",
            issuer: "GaleriaApi.Tests",
            audience: "GaleriaApi.Tests.Client",
            expirationMinutes: 60,
            preAuthExpirationMinutes: 5);
    }
}
