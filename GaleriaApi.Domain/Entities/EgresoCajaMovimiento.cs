namespace GaleriaApi.Domain.Entities;

public sealed class EgresoCajaMovimiento
{
    public int MovimientoId { get; set; }
    public string? Recibo { get; set; }
    public DateTime? Fecha { get; set; }
    public string? Op { get; set; }
    public string? Codigo { get; set; }
    public string? CCodigo { get; set; }
    public string? DNI { get; set; }
    public string? Afiliado { get; set; }
    public string? Concepto { get; set; }
    public string? Grupo { get; set; }
    public decimal? MontoS { get; set; }
    public decimal? MontoD { get; set; }
    public string? Moneda { get; set; }
    public int? Reg { get; set; }
    public string? Obs { get; set; }
    public string? Serie { get; set; }
    public bool Estado { get; set; }
    public DateTime FechaCreacion { get; set; }
    public DateTime? FechaAnu { get; set; }
    /// <summary>Con qué tipo de cambio del día se registró, si fue en dólares.</summary>
    public decimal? TipoCambio { get; set; }
    public int? TipoCambioDiaId { get; set; }
}