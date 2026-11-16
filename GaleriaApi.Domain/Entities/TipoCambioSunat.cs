namespace GaleriaApi.Domain.Entities;

public sealed class TipoCambioSunat
{
    public int TipoCambioId { get; set; }
    public DateOnly Fecha { get; set; }
    public decimal Compra { get; set; }
    public decimal Venta { get; set; }
    public string Moneda { get; set; } = "USD";
    public string Fuente { get; set; } = "SUNAT";
    public DateTime FechaRegistro { get; set; }
}
