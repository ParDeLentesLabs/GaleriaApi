using GaleriaApi.Api.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace GaleriaApi.Api.Filters;

/// <summary>
/// Un rol de consulta no escribe. Se bloquea aqui y no solo escondiendo botones:
/// la interfaz se puede saltar, la API no. Deja pasar los GET y las rutas de
/// autenticacion, que necesitan POST para poder iniciar sesion.
/// <para>Va como filtro de autorizacion, antes de leer el cuerpo: como filtro de accion el rol de consulta recibia
/// primero el 400 o el 415 de la validacion en vez de «su rol es de consulta» (I-03 del CODIGO 123).</para>
/// </summary>
public sealed class SoloLecturaFilter : IAsyncAuthorizationFilter
{
    private static readonly string[] VerbosDeLectura = ["GET", "HEAD", "OPTIONS"];

    public Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var request = context.HttpContext.Request;

        if (VerbosDeLectura.Contains(request.Method, StringComparer.OrdinalIgnoreCase)
            || !context.HttpContext.User.HasClaim("solo_lectura", "true")
            || EsRutaDeAutenticacion(request.Path)
            || EsConsultaPorPost(context))
        {
            return Task.CompletedTask;
        }

        context.Result = new ObjectResult(new
        {
            message = "Su rol es de consulta: puede ver y exportar, pero no registrar ni modificar información.",
            codigo = "SOLO_LECTURA",
        })
        {
            StatusCode = StatusCodes.Status403Forbidden,
        };
        return Task.CompletedTask;
    }

    /// <summary>Un POST marcado como de solo consulta (B-49 del CODIGO 123: la vista previa del memorándum).</summary>
    private static bool EsConsultaPorPost(AuthorizationFilterContext context) =>
        context.ActionDescriptor.EndpointMetadata?.OfType<ConsultaPorPostAttribute>().Any() == true;

    /// <summary>Login, elegir galeria y cerrar sesion son POST y tienen que funcionar igual.</summary>
    private static bool EsRutaDeAutenticacion(PathString path) =>
        path.StartsWithSegments("/api/auth", StringComparison.OrdinalIgnoreCase);
}
