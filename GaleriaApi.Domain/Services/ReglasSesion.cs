using GaleriaApi.Domain.Entities.Auth;

namespace GaleriaApi.Domain.Services;

public enum EstadoSesion
{
    Vigente,
    NoExiste,
    Cerrada,
    Vencida,
    Inactiva,
}

/// <summary>Por qué se cerró una sesión (columna MotivoCierre).</summary>
public static class MotivosCierreSesion
{
    public const string Salio = "salio";
    public const string Inactividad = "inactividad";
    public const string Administrador = "administrador";
    public const string Permisos = "permisos";
    public const string Clave = "clave";
    public const string Estado = "estado";
    public const string Bloqueo = "bloqueo";
}

/// <summary>
/// Cuándo sigue vigente una sesión (S-11 y F-02 del registro). El token solo prueba quién es la persona; el servidor
/// decide si esa sesión se puede seguir usando: no se cerró, no llegó a su límite de 12 horas y la persona la usó en los
/// últimos 30 minutos. Cambiar de galería no la renueva: conserva el mismo límite.
/// </summary>
public static class ReglasSesion
{
    public const int MinutosDeInactividad = 30;

    /// <summary>La pantalla avisa cuando faltan estos minutos para cerrar por inactividad.</summary>
    public const int MinutosDeAvisoPrevio = 2;

    public static EstadoSesion Evaluar(SesionUsuario? sesion, DateTime ahoraUtc, TimeSpan inactividad)
    {
        if (sesion is null) return EstadoSesion.NoExiste;
        if (sesion.CerradaEnUtc is not null) return EstadoSesion.Cerrada;
        if (ahoraUtc >= sesion.ExpiraEnUtc) return EstadoSesion.Vencida;
        if (ahoraUtc - sesion.UltimaActividadUtc >= inactividad) return EstadoSesion.Inactiva;
        return EstadoSesion.Vigente;
    }

    /// <summary>El código y el texto que recibe la pantalla cuando la sesión ya no sirve.</summary>
    public static (string Codigo, string Mensaje) Respuesta(EstadoSesion estado, string? motivoCierre, TimeSpan inactividad)
    {
        var minutos = (int)Math.Round(inactividad.TotalMinutes);
        return estado switch
        {
            EstadoSesion.Vencida => ("SESION_EXPIRADA", "Su sesión llegó al límite de duración. Vuelva a ingresar."),
            EstadoSesion.Inactiva => ("SESION_INACTIVA", $"Su sesión se cerró por inactividad ({minutos} minutos sin usar el sistema). Vuelva a ingresar."),
            EstadoSesion.Cerrada => ("SESION_CERRADA", motivoCierre switch
            {
                MotivosCierreSesion.Inactividad => $"Su sesión se cerró por inactividad ({minutos} minutos sin usar el sistema). Vuelva a ingresar.",
                MotivosCierreSesion.Administrador => "Un administrador cerró su sesión. Vuelva a ingresar.",
                MotivosCierreSesion.Permisos => "Cambiaron sus permisos o su acceso: vuelva a ingresar.",
                MotivosCierreSesion.Clave => "Se cambió su clave: vuelva a ingresar con la nueva.",
                MotivosCierreSesion.Estado => "Su usuario ya no está activo. Pida a la administración que lo revise.",
                MotivosCierreSesion.Bloqueo => "Su cuenta fue bloqueada. Avise a la administración.",
                _ => "La sesión terminó: vuelva a ingresar.",
            }),
            _ => ("SESION_INVALIDA", "La sesión terminó: vuelva a ingresar."),
        };
    }
}
