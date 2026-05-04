namespace GaleriaApi.Domain.Entities;

public sealed class DeudaLinea
{
    public int EmpresaId { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public int? Reg { get; init; }
    public string? Piso { get; init; }
    public DateTime FechaVencimiento { get; init; }
    public DateTime Desde { get; init; }
    public DateTime Hasta { get; init; }
    public decimal Importe { get; init; }
    public string Mes { get; init; } = string.Empty;
    public int Anno { get; init; }
    public string Moneda { get; init; } = "SOLES";
}
