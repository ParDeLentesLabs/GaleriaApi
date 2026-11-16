using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using GaleriaApi.Application.Interfaces.Security;
using GaleriaApi.Domain.Entities.Auth;
using Microsoft.IdentityModel.Tokens;

namespace GaleriaApi.Infrastructure.Security;

public sealed class JwtTokenGenerator : IJwtTokenGenerator
{
    private readonly string _secretKey;
    private readonly string _issuer;
    private readonly string _audience;
    private readonly int _expirationMinutes;
    private readonly int _preAuthExpirationMinutes;

    public JwtTokenGenerator(string secretKey, string issuer, string audience, int expirationMinutes = 60, int preAuthExpirationMinutes = 5)
    {
        _secretKey = secretKey;
        _issuer = issuer;
        _audience = audience;
        _expirationMinutes = expirationMinutes;
        _preAuthExpirationMinutes = preAuthExpirationMinutes;
    }

    public (string token, DateTime expiration) GeneratePreAuthToken(Usuario usuario)
    {
        return BuildToken(usuario, [], null, null, _preAuthExpirationMinutes, "pre_auth");
    }

    public (string token, DateTime expiration) GenerateToken(Usuario usuario, List<string> roles)
    {
        return GenerateToken(usuario, roles, null, null);
    }

    public (string token, DateTime expiration) GenerateToken(Usuario usuario, List<string> roles, int? empresaId, string? empresaNombre, bool soloLectura = false, IReadOnlyCollection<int>? moduloIds = null, Guid? sesionId = null, DateTime? venceUtc = null)
    {
        return BuildToken(usuario, roles, empresaId, empresaNombre, _expirationMinutes, "access", soloLectura, moduloIds, sesionId, venceUtc);
    }

    private (string token, DateTime expiration) BuildToken(Usuario usuario, List<string> roles, int? empresaId, string? empresaNombre, int expirationMinutes, string tokenType, bool soloLectura = false, IReadOnlyCollection<int>? moduloIds = null, Guid? sesionId = null, DateTime? venceUtc = null)
    {
        var tokenHandler = new JwtSecurityTokenHandler();
        var key = Encoding.UTF8.GetBytes(_secretKey);
        // Con una sesión del servidor, el token vence cuando ella: cambiar de galería no lo alarga (F-02).
        var expiration = venceUtc ?? DateTime.UtcNow.AddMinutes(expirationMinutes);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, usuario.UsuarioId.ToString()),
            new(ClaimTypes.Name, usuario.Nombre),
            new(ClaimTypes.Email, usuario.Email),
            new("token_type", tokenType),
            new(JwtRegisteredClaimNames.Sub, usuario.UsuarioId.ToString()),
            new(JwtRegisteredClaimNames.Email, usuario.Email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(JwtRegisteredClaimNames.Iat, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64)
        };

        if (!string.IsNullOrWhiteSpace(usuario.NombreUsuario))
        {
            claims.Add(new Claim("username", usuario.NombreUsuario));
        }

        // Sesión del servidor a la que pertenece este token. Sin ella (o con una cerrada) el token no sirve (S-11).
        if (sesionId.HasValue)
        {
            claims.Add(new Claim("sid", sesionId.Value.ToString()));
        }

        // Marca del administrador supremo. Va aparte del rol porque el rol se puede
        // renombrar o revocar desde la propia pantalla de Accesos, y de esta marca
        // depende quien puede entrar a esa pantalla.
        if (usuario.IsSuperAdmin)
        {
            claims.Add(new Claim("is_superadmin", "true"));
        }

        // Rol de consulta: el filtro de escritura rechaza cualquier POST/PUT/DELETE.
        if (soloLectura && !usuario.IsSuperAdmin)
        {
            claims.Add(new Claim("solo_lectura", "true"));
        }

        // Modulos asignados por la matriz del rol. Van en un solo claim separados por
        // coma: como claims sueltos serian sesenta y el token se hincharia.
        if (moduloIds is { Count: > 0 })
        {
            claims.Add(new Claim("modulos", string.Join(',', moduloIds)));
        }

        if (empresaId.HasValue)
        {
            claims.Add(new Claim("empresa_id", empresaId.Value.ToString()));
            if (!string.IsNullOrWhiteSpace(empresaNombre))
            {
                claims.Add(new Claim("empresa_nombre", empresaNombre));
            }
        }

        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = expiration,
            Issuer = _issuer,
            Audience = _audience,
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha512Signature)
        };

        var token = tokenHandler.CreateToken(tokenDescriptor);
        return (tokenHandler.WriteToken(token), expiration);
    }

    public ClaimsPrincipal? ValidateToken(string token)
    {
        try
        {
            var tokenHandler = new JwtSecurityTokenHandler();
            var key = Encoding.UTF8.GetBytes(_secretKey);

            var validationParameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(key),
                ValidateIssuer = true,
                ValidIssuer = _issuer,
                ValidateAudience = true,
                ValidAudience = _audience,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero
            };

            var principal = tokenHandler.ValidateToken(token, validationParameters, out var validatedToken);
            if (validatedToken is JwtSecurityToken jwtToken &&
                jwtToken.Header.Alg.Equals(SecurityAlgorithms.HmacSha512Signature, StringComparison.InvariantCultureIgnoreCase))
            {
                return principal;
            }

            return null;
        }
        catch
        {
            return null;
        }
    }
}
