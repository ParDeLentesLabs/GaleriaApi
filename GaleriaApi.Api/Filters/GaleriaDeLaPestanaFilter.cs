using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace GaleriaApi.Api.Filters;

/// <summary>
/// S-31 (auditoría multi-galería del 09/12/2026): el token vive en el almacenamiento del navegador, que comparten todas las
/// pestañas. Si en una pestaña se cambia de galería, la otra sigue mostrando la anterior pero sus pedidos ya salen con el
/// token de la nueva: un egreso, un gasto o «Cerrar caja del día» caían en la galería equivocada.
/// <para>Cada pestaña manda en <see cref="Cabecera"/> la galería que está mostrando. Si no es la del token, se responde 409
/// <c>GALERIA_CAMBIADA</c> y no se hace nada; la pestaña avisa y se recarga con la galería vigente. Sin la cabecera (otros
/// clientes, pedidos viejos) todo sigue como antes. Las rutas de <c>/api/auth</c> quedan fuera: ahí se elige la galería.</para>
/// </summary>
public sealed class GaleriaDeLaPestanaFilter : IAuthorizationFilter
{
    public const string Cabecera = "X-Galeria";
    public const string Codigo = "GALERIA_CAMBIADA";

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        if (http.User.Identity?.IsAuthenticated != true || !http.User.HasClaim("token_type", "access")) return;
        if (http.Request.Path.StartsWithSegments("/api/auth", StringComparison.OrdinalIgnoreCase)) return;

        var deLaPestana = http.Request.Headers[Cabecera].ToString();
        var delToken = http.User.FindFirst("empresa_id")?.Value;
        if (!HayConflicto(deLaPestana, delToken)) return;

        var nombre = http.User.FindFirst("empresa_nombre")?.Value;
        context.Result = new ObjectResult(new
        {
            message = Mensaje(nombre),
            codigo = Codigo,
            galeriaId = int.TryParse(delToken, out var id) ? id : (int?)null,
            galeria = nombre,
        })
        {
            StatusCode = StatusCodes.Status409Conflict,
        };
    }

    /// <summary>true si la pestaña dice qué galería muestra y no es la del token.</summary>
    public static bool HayConflicto(string? galeriaDeLaPestana, string? galeriaDelToken)
    {
        if (!int.TryParse(galeriaDeLaPestana?.Trim(), out var pestana)) return false;
        if (!int.TryParse(galeriaDelToken, out var token)) return false;
        return pestana != token;
    }

    public static string Mensaje(string? galeriaVigente) =>
        (string.IsNullOrWhiteSpace(galeriaVigente)
            ? "En otra pestaña se cambió de galería. "
            : $"En otra pestaña se cambió a la galería «{galeriaVigente}». ") +
        "Esta pestaña mostraba otra galería, así que no se grabó nada: se recargará con la galería vigente.";
}
