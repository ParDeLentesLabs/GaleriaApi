namespace GaleriaApi.Domain.Entities.Auth;

/// <summary>
/// Un aviso para los SuperAdmin (dbo.AvisoSeguridad): por ahora, «cuenta bloqueada por intentos fallidos». Queda a la
/// vista hasta que alguien lo atiende (por ejemplo, desbloqueando la cuenta).
/// </summary>
public sealed class AvisoSeguridad
{
    public const string TipoCuentaBloqueada = "CUENTA_BLOQUEADA";

    public int AvisoSeguridadId { get; set; }
    public string Tipo { get; set; } = string.Empty;
    public int? UsuarioId { get; set; }
    public string Titulo { get; set; } = string.Empty;
    public string? Detalle { get; set; }
    public DateTime FechaUtc { get; set; }
    public bool Atendido { get; set; }
    public int? AtendidoPor { get; set; }
    public DateTime? AtendidoUtc { get; set; }
}
