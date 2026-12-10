namespace GaleriaApi.Domain.Entities;

public sealed class Padron
{
    public int PadronId { get; set; }
    public int EmpresaId { get; set; }
    public string Puesto { get; set; } = string.Empty;
    public int? Reg { get; set; }
    public int? PisoId { get; set; }
    public string? PisoNombre { get; set; }
    public string? PisoTexto { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? Situacion { get; set; }
    public string EstadoContrato { get; set; } = "LIBRE";
    public string? Ruc { get; set; }
    public string? Dni { get; set; }
    public string? RepresentanteLegal { get; set; }
    public string? Telefono { get; set; }
    public string? Celular { get; set; }
    public string? Fax { get; set; }
    public string? Direccion { get; set; }
    public string? NumeroPartida { get; set; }
    public string? NumeroCarnet { get; set; }
    public string? Observaciones { get; set; }
    public decimal? Metraje { get; set; }
    public decimal? PagoMensual { get; set; }
    public DateTime? FechaInicio { get; set; }
    public DateTime? FechaFin { get; set; }
    public decimal? NumeroMeses { get; set; }
    public int? Orden { get; set; }
    public string? Moneda { get; set; }
    public string? Libre { get; set; }
    public string? CancelaAlquiler { get; set; }
    public string? CancelaMantenimiento { get; set; }
    public string? Upe { get; set; }
    public bool Activo { get; set; }
    public int? TiendaId { get; set; }
    public int? InquilinoId { get; set; }

    /// <summary>Versión de la fila al leerla (S-32): se devuelve al guardar para no pisar el cambio de otra persona.</summary>
    public long? Version { get; set; }
}
