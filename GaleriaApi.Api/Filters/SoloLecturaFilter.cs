using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace GaleriaApi.Api.Filters;

/// <summary>
/// Un rol de consulta no escribe. Se bloquea aqui y no solo escondiendo botones:
/// la interfaz se puede saltar, la API no. Deja pasar los GET y las rutas de
/// autenticacion, que necesitan POST para poder iniciar sesion.
/// </summary>
public sealed class SoloLecturaFilter : IAsyncActionFilter
{
    private static readonly string[] VerbosDeLectura = ["GET", "HEAD", "OPTIONS"];

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var request = context.HttpContext.Request;

        if (VerbosDeLectura.Contains(request.Method, StringComparer.OrdinalIgnoreCase)
            || !context.HttpContext.User.HasClaim("solo_lectura", "true")
            || EsRutaDeAutenticacion(request.Path))
        {
            await next();
            return;
        }

        context.Result = new ObjectResult(new
        {
            message = "Su rol es de consulta: puede ver y exportar, pero no registrar ni modificar información.",
            codigo = "SOLO_LECTURA",
        })
        {
            StatusCode = StatusCodes.Status403Forbidden,
        };
    }

    /// <summary>Login, elegir galeria y cerrar sesion son POST y tienen que funcionar igual.</summary>
    private static bool EsRutaDeAutenticacion(PathString path) =>
        path.StartsWithSegments("/api/auth", StringComparison.OrdinalIgnoreCase);
}
