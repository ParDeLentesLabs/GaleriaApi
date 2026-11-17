using System.Security.Claims;
using GaleriaApi.Application.Interfaces.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace GaleriaApi.Api.Filters;

/// <summary>
/// Un token de acceso solo sirve mientras su sesión del servidor siga vigente (S-11 y F-02): no se cerró, no llegó a su
/// límite (12 horas o la hora de cierre del día) y, si hay cierre por inactividad, la persona la usó hace poco. Cada pedido cuenta como uso, salvo los que la pantalla
/// marca como de segundo plano. Los tokens de ingreso (pre_auth) no tienen sesión todavía y pasan.
/// <para>
/// Sin este filtro, un token robado o dejado en una PC compartida servía hasta 12 horas, y quitarle permisos a alguien no
/// surtía efecto hasta que su token vencía.
/// </para>
/// </summary>
public sealed class SesionActivaFilter(ISesionService sesiones, ILogger<SesionActivaFilter> logger) : IAsyncAuthorizationFilter
{
    /// <summary>La pantalla lo manda en los pedidos que no son de la persona (no deben mantener viva la sesión).</summary>
    public const string CabeceraSegundoPlano = "X-Segundo-Plano";

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var usuario = context.HttpContext.User;
        if (usuario.Identity?.IsAuthenticated != true) return;
        if (!usuario.HasClaim("token_type", "access")) return;

        if (!int.TryParse(usuario.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var usuarioId)
            || !Guid.TryParse(usuario.FindFirst("sid")?.Value, out var sesionId))
        {
            // Un token de acceso sin sesión es de antes de este control: no sirve, hay que ingresar de nuevo.
            context.Result = Rechazo("SESION_INVALIDA", "La sesión terminó: vuelva a ingresar.");
            return;
        }

        ResultadoSesion resultado;
        try
        {
            var cuentaActividad = !context.HttpContext.Request.Headers.ContainsKey(CabeceraSegundoPlano);
            resultado = await sesiones.ValidarAsync(sesionId, usuarioId, cuentaActividad);
        }
        catch (Exception ex)
        {
            // Sin base no hay pedido que funcione igual: no se corta la sesión por un corte momentáneo.
            logger.LogWarning(ex, "No se pudo comprobar la sesión {SesionId}", sesionId);
            return;
        }

        if (resultado.Vigente) return;

        context.Result = Rechazo(resultado.Codigo ?? "SESION_INVALIDA", resultado.Mensaje ?? "La sesión terminó: vuelva a ingresar.");
    }

    private static ObjectResult Rechazo(string codigo, string mensaje) =>
        new(new { message = mensaje, codigo }) { StatusCode = StatusCodes.Status401Unauthorized };
}
