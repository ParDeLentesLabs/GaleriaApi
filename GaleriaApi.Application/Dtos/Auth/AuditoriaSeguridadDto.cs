namespace GaleriaApi.Application.Dtos.Auth;

public sealed class AuditoriaSeguridadDto
{
    public long AuditoriaSeguridadId { get; set; }
    public int? ActorUsuarioId { get; set; }
    public string Accion { get; set; } = string.Empty;
    public string Entidad { get; set; } = string.Empty;
    public string? EntidadId { get; set; }
    public string? Detalle { get; set; }
    public DateTime FechaUtc { get; set; }
}
