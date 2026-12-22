namespace GaleriaApi.Domain.Entities;

public sealed class PadronSaveModel
{
    public string Puesto { get; init; } = string.Empty;
    public int? Reg { get; init; }
    public int? PisoId { get; init; }
    public string? PisoTexto { get; init; }
    public string Nombre { get; init; } = string.Empty;
    public string? Situacion { get; init; }
    public string? Ruc { get; init; }
    public string? Dni { get; init; }
    public string? RepresentanteLegal { get; init; }
    public string? Telefono { get; init; }
    public string? Celular { get; init; }
    public string? Direccion { get; init; }
    public string? Email { get; init; }
    public string? Fax { get; init; }
    public string? NumeroPartida { get; init; }
    public string? NumeroCarnet { get; init; }
    public string? Observaciones { get; init; }
    public string? Observaciones1 { get; init; }
    public decimal? MontoAlquiler { get; init; }
    public decimal? Metraje { get; init; }
    public DateTime? FechaInicio { get; init; }
    public DateTime? FechaFin { get; init; }
    public decimal? NumeroMeses { get; init; }
    public int? Orden { get; init; }
    public string? OrdenPuesto { get; init; }
    public decimal? MontoTotal { get; init; }
    public decimal? MontoBase { get; init; }
    public decimal? MontoArbitrios { get; init; }
    public decimal? PagoMensual { get; init; }
    public decimal? Arbitrio { get; init; }
    public decimal? Varios { get; init; }
    public decimal? Diferencia { get; init; }
    public DateTime? FechaInicioMes { get; init; }
    public string? Mes { get; init; }
    public int? Anno { get; init; }
    public decimal? Luz { get; init; }
    public decimal? LecturaAnterior { get; init; }
    public decimal? LecturaActual { get; init; }
    public decimal? Consumo { get; init; }
    public string? MarcaLuz { get; init; }
    public string? ReciboLuz { get; init; }
    public decimal? LecturaAnterior1 { get; init; }
    public decimal? LecturaActual1 { get; init; }
    public decimal? ConsumoAgua { get; init; }
    public decimal? CargoFijo { get; init; }
    public decimal? Redondeo { get; init; }
    public decimal? TotalFactura { get; init; }
    public string? CancelaAlquiler { get; init; }
    public string? CancelaMantenimiento { get; init; }
    public string? Marca { get; init; }
    public string? Activo { get; init; }
    public string? Moneda { get; init; }
    public string? Libre { get; init; }
    public string? Upe { get; init; }
    public int? TiendaId { get; init; }
    public int? InquilinoId { get; init; }

    /// <summary>La versión que trajo la ficha al abrirla (S-32). Sin ella se guarda como antes.</summary>
    public long? Version { get; init; }
}
