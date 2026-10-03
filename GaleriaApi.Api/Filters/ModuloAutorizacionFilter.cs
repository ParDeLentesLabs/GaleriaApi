using System.Reflection;
using GaleriaApi.Api.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;

namespace GaleriaApi.Api.Filters;

/// <summary>
/// Hace valer la matriz de modulos tambien en la API. Antes solo armaba el menu: el
/// modulo no aparecia en la barra lateral, pero escribiendo la URL a mano la peticion
/// pasaba igual.
///
/// Deniega por omision: un controlador sin [Modulo], [LecturaLibre] o [AccesoLibre]
/// no responde a nadie salvo al administrador supremo. Asi, si manana se agrega un
/// controlador y se olvida declararlo, queda cerrado y no abierto.
/// </summary>
public sealed class ModuloAutorizacionFilter : IAsyncAuthorizationFilter
{
    private static readonly string[] VerbosDeLectura = ["GET", "HEAD", "OPTIONS"];

    public Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        if (context.ActionDescriptor is not ControllerActionDescriptor accion)
        {
            return Task.CompletedTask;
        }

        // Sin autenticar no es asunto de este filtro: responde el de autenticacion.
        if (context.HttpContext.User.Identity?.IsAuthenticated != true)
        {
            return Task.CompletedTask;
        }

        // El administrador supremo lo ve todo, por definicion. Se comprueban la marca
        // y el rol: hay cuentas que son SuperAdmin por rol sin tener la marca puesta.
        if (context.HttpContext.User.HasClaim("is_superadmin", "true")
            || context.HttpContext.User.IsInRole("SuperAdmin"))
        {
            return Task.CompletedTask;
        }

        if (Tiene<AccesoLibreAttribute>(accion))
        {
            return Task.CompletedTask;
        }

        // La lectura libre de la clase no pisa el [Modulo] propio de una acción: una acción que pide su módulo lo pide
        // también para leer (las adendas de Ver Padrón, F-11 del CODIGO 123). La [LecturaLibre] de la acción sí manda.
        var moduloDeLaAccion = accion.MethodInfo.GetCustomAttribute<ModuloAttribute>();
        var lecturaLibre = accion.MethodInfo.GetCustomAttribute<LecturaLibreAttribute>() is not null
                        || (moduloDeLaAccion is null && accion.ControllerTypeInfo.GetCustomAttribute<LecturaLibreAttribute>() is not null);
        var esLectura = VerbosDeLectura.Contains(context.HttpContext.Request.Method, StringComparer.OrdinalIgnoreCase);
        if (esLectura && lecturaLibre)
        {
            return Task.CompletedTask;
        }

        var requeridos = moduloDeLaAccion?.ModuloIds
                      ?? accion.ControllerTypeInfo.GetCustomAttribute<ModuloAttribute>()?.ModuloIds;

        if (requeridos is { Length: > 0 } && TieneAlguno(context, requeridos))
        {
            return Task.CompletedTask;
        }

        context.Result = new ObjectResult(new
        {
            message = "Su rol no tiene acceso a este módulo.",
            codigo = "MODULO_NO_ASIGNADO",
        })
        {
            StatusCode = StatusCodes.Status403Forbidden,
        };

        return Task.CompletedTask;
    }

    private static bool Tiene<T>(ControllerActionDescriptor accion) where T : Attribute =>
        accion.MethodInfo.GetCustomAttribute<T>() is not null
     || accion.ControllerTypeInfo.GetCustomAttribute<T>() is not null;

    private static bool TieneAlguno(AuthorizationFilterContext context, int[] requeridos)
    {
        var claim = context.HttpContext.User.FindFirst("modulos")?.Value;
        if (string.IsNullOrWhiteSpace(claim)) return false;

        var asignados = claim.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return requeridos.Any(id => asignados.Contains(id.ToString(), StringComparer.Ordinal));
    }
}
