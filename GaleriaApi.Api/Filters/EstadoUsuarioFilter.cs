using System.Collections.Concurrent;
using System.Security.Claims;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace GaleriaApi.Api.Filters;

/// <summary>
/// Una cuenta desactivada o eliminada en Accesos deja de operar aunque tenga un token vigente (dura 12 h). Antes
/// el token seguía sirviendo hasta vencer y, con la confirmación de galería, se podía renovar sin fin (QA 123, F-01).
/// El estado se consulta como mucho una vez cada <see cref="EstadoUsuarioCache.Vigencia"/> por usuario.
/// </summary>
public sealed class EstadoUsuarioFilter(
    IUsuarioRepository usuarios,
    EstadoUsuarioCache estados,
    ILogger<EstadoUsuarioFilter> logger) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var usuario = context.HttpContext.User;
        if (usuario.Identity?.IsAuthenticated != true
            || !int.TryParse(usuario.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var usuarioId))
        {
            return;
        }

        bool activo;
        try
        {
            activo = await estados.EstaActivoAsync(usuarioId, usuarios);
        }
        catch (Exception ex)
        {
            // S-34: sin poder comprobarlo no se deja pasar (antes el pedido seguía). Es un 503, no un 401: la sesión no se corta
            // por un corte momentáneo de la base, y la pantalla muestra la franja de «sin conexión» y reintenta.
            logger.LogWarning(ex, "No se pudo comprobar el estado del usuario {UsuarioId}", usuarioId);
            context.Result = SesionActivaFilter.NoSePudoComprobar();
            return;
        }

        if (activo) return;

        context.Result = new ObjectResult(new
        {
            message = "Su usuario no está activo. Pida a la administración que lo revise.",
            codigo = "USUARIO_INACTIVO",
        })
        {
            StatusCode = StatusCodes.Status401Unauthorized,
        };
    }
}

/// <summary>Recuerda por unos segundos si cada usuario está «Activo», para no consultar la base en cada pedido.</summary>
public sealed class EstadoUsuarioCache(TimeProvider reloj)
{
    public static readonly TimeSpan Vigencia = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<int, (bool Activo, DateTimeOffset Hasta)> _estados = new();

    public async Task<bool> EstaActivoAsync(int usuarioId, IUsuarioRepository usuarios)
    {
        var ahora = reloj.GetUtcNow();
        if (_estados.TryGetValue(usuarioId, out var guardado) && guardado.Hasta > ahora)
        {
            return guardado.Activo;
        }

        var usuario = await usuarios.ObtenerPorIdAsync(usuarioId);
        var activo = usuario is not null
                     && string.Equals(usuario.Estado?.Trim(), "Activo", StringComparison.OrdinalIgnoreCase);
        _estados[usuarioId] = (activo, ahora + Vigencia);
        return activo;
    }
}
