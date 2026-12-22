namespace GaleriaApi.Application.Dtos;

public sealed class PadronDto
{
    public int Id { get; init; }
    public int EmpresaId { get; init; }
    public string Puesto { get; init; } = string.Empty;
    public int? Reg { get; init; }
    /// <summary>Archivos del contrato firmado (escaneado) que tiene; solo lo llena la lista paginada.</summary>
    public int ContratoFirmados { get; set; }
    public int? PisoId { get; init; }
    public string? Piso { get; init; }
    public string? PisoTexto { get; init; }
    public string Nombre { get; init; } = string.Empty;
    public string? Situacion { get; init; }
    public string? Ruc { get; init; }
    public string? Dni { get; init; }
    public string? RepresentanteLegal { get; init; }
    public string? Telefono { get; init; }
    public string? Celular { get; init; }
    public string? Fax { get; init; }
    public string? Direccion { get; init; }
    public string? NumeroPartida { get; init; }
    public string? NumeroCarnet { get; init; }
    public string? Observaciones { get; init; }
    public decimal? Metraje { get; init; }
    public decimal? PagoMensual { get; init; }
    public DateTime? FechaInicio { get; init; }
    public DateTime? FechaFin { get; init; }
    public decimal? NumeroMeses { get; init; }
    public int? Orden { get; init; }
    public string? Moneda { get; init; }
    public string? Libre { get; init; }
    public string? CancelaAlquiler { get; init; }
    public string? CancelaMantenimiento { get; init; }
    public string? Upe { get; init; }
    public bool Activo { get; init; }
    public int? TiendaId { get; init; }
    public int? InquilinoId { get; init; }

    /// <summary>Versión de la fila al leerla (S-32): se devuelve al guardar para no pisar el cambio de otra persona.</summary>
    public long? Version { get; init; }
}
