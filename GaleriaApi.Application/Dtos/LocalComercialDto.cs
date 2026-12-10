namespace GaleriaApi.Application.Dtos;

public sealed class LocalComercialDto
{
    public int TiendaId { get; init; }
    public int EmpresaId { get; init; }
    public int? PisoId { get; init; }
    public string? PisoTexto { get; init; }
    public string Codigo { get; init; } = string.Empty;
    public int? Reg { get; init; }
    public string? Nombre { get; init; }
    public string? Ruc { get; init; }
    public string? Dni { get; init; }
    public string? RepresentanteLegal { get; init; }
    public string? Telefono { get; init; }
    public string? Celular { get; init; }
    public string? Direccion { get; init; }
    public decimal? Metraje { get; init; }
    public DateTime? FechaInicio { get; init; }
    public DateTime? FechaFin { get; init; }
    public decimal? PagoMensual { get; init; }
    public string? Moneda { get; init; }
    public string? Situacion { get; init; }
    public string? Activo { get; init; }
    public string? TiendaLibre { get; init; }
    public string? Upe { get; init; }
    public string? PartidaElectronica { get; init; }
    public string? CancelaAl { get; init; }
    public string? CancelaMa { get; init; }
    public int? Orden { get; init; }
    public string? OrdenP { get; init; }
    public DateTime CreatedAt { get; init; }

    /// <summary>Versión de la fila al leerla (S-32): se devuelve al guardar para no pisar el cambio de otra persona.</summary>
    public long? Version { get; init; }
}
