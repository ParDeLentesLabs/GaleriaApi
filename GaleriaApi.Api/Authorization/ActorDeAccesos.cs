using System.Security.Claims;
using GaleriaApi.Application.Dtos.Auth;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Authorization;

/// <summary>Quién hace el pedido en Accesos, leído del token, y cómo se traduce el resultado del servicio a HTTP.</summary>
public static class ActorDeAccesos
{
    public static ActorAccesos Desde(ClaimsPrincipal usuario) => new(
        int.TryParse(usuario.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null,
        usuario.HasClaim("is_superadmin", "true") || usuario.IsInRole("SuperAdmin"),
        Guid.TryParse(usuario.FindFirst("sid")?.Value, out var sesion) ? sesion : null,
        int.TryParse(usuario.FindFirst("empresa_id")?.Value, out var empresa) ? empresa : null);

    /// <summary>200 si salió bien, 403 si esa persona no tiene alcance sobre eso, 400 en cualquier otro caso.</summary>
    public static ActionResult Resultado<T>(this ControllerBase controlador, ApiResponse<T> respuesta)
    {
        if (respuesta.Success) return controlador.Ok(respuesta);
        return respuesta.Codigo == CodigosApiResponse.SinAlcance
            ? controlador.StatusCode(StatusCodes.Status403Forbidden, respuesta)
            : controlador.BadRequest(respuesta);
    }
}
