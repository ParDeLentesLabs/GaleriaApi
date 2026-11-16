namespace GaleriaApi.Application.Dtos;

public sealed class EgresoCajaDto
{
    public int MovimientoId { get; init; }
    public string Recibo { get; init; } = string.Empty;
    public DateTime? Fecha { get; init; }
    public string? Codigo { get; init; }
    public string? Ccodigo { get; init; }
    public string? Dni { get; init; }
    public string? Afiliado { get; init; }
    public string? Concepto { get; init; }
    public string? Grupo { get; init; }
    public decimal MontoS { get; init; }
    public decimal MontoD { get; init; }
    public string? Moneda { get; init; }
    public int? Reg { get; init; }
    public string? Obs { get; init; }
    public string? Serie { get; init; }
    public bool Estado { get; init; }
    /// <summary>Día en que se anuló (Estado = false).</summary>
    public DateTime? FechaAnu { get; init; }
    /// <summary>Tipo de cambio del día con el que se registró un egreso en dólares, y su número.</summary>
    public decimal? TipoCambio { get; init; }
    public int? TipoCambioDiaId { get; init; }
}