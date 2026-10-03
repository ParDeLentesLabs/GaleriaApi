using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace GaleriaApi.Api.Authorization;

/// <summary>
/// La acción solo la hace la administración: el administrador de la galería (AdminGaleria) o el
/// SuperAdmin. Se usa para anular egresos y gastos, que el nivel 2 de FoxPro (Cobranzas) no podía.
/// Corre después del filtro de módulos: primero hay que tener el módulo y además ser administración.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class SoloAdministracionAttribute(string mensaje = "Anular lo hace la administración: el administrador de la galería o el SuperAdmin.")
    : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var usuario = context.HttpContext.User;
        // Sin autenticar responde el filtro de autenticación.
        if (usuario.Identity?.IsAuthenticated != true || Administracion.EsAdministrador(usuario))
        {
            return;
        }

        context.Result = new ObjectResult(new { message = mensaje, codigo = "SOLO_ADMINISTRACION" })
        {
            StatusCode = StatusCodes.Status403Forbidden,
        };
    }
}

/// <summary>Quién es «la administración»: el SuperAdmin (por marca o por rol) y el administrador de la galería.</summary>
public static class Administracion
{
    public static bool EsAdministrador(ClaimsPrincipal usuario) =>
        usuario.HasClaim("is_superadmin", "true")
        || usuario.IsInRole("SuperAdmin")
        || usuario.IsInRole("AdminGaleria");
}
