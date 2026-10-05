namespace GaleriaApi.Domain.Entities.Auth;

/// <summary>
/// Una sesión de trabajo abierta con un token de acceso (dbo.SesionUsuario). El servidor decide si sigue vigente:
/// se cierra al salir, por inactividad, al llegar a su límite o cuando la administración cambia algo de esa persona.
/// Todas las horas son UTC.
/// </summary>
public sealed class SesionUsuario
{
    public Guid SesionId { get; set; }
    public int UsuarioId { get; set; }
    public int? EmpresaId { get; set; }
    public DateTime InicioUtc { get; set; }
    public DateTime UltimaActividadUtc { get; set; }

    /// <summary>Límite absoluto: aunque la persona esté trabajando, la sesión termina aquí.</summary>
    public DateTime ExpiraEnUtc { get; set; }

    public DateTime? CerradaEnUtc { get; set; }
    public string? MotivoCierre { get; set; }
    public string? Ip { get; set; }
    public string? Navegador { get; set; }
}

/// <summary>Una sesión abierta con los datos de quien la tiene, para la pestaña de sesiones de Accesos.</summary>
public sealed class SesionActiva
{
    public SesionUsuario Sesion { get; set; } = new();
    public string Email { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string? Galeria { get; set; }
}
