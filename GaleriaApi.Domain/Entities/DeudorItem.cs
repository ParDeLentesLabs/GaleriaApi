namespace GaleriaApi.Domain.Entities;

/// <summary>
/// Tienda con saldo neto de deuda pendiente (FoxPro: cursor CTAS_x en DEUDORES).
/// </summary>
public sealed class DeudorItem
{
    public string Puesto { get; init; } = string.Empty;
    public string? Piso { get; init; }
    public string? Nombre { get; init; }
    public decimal Soles { get; init; }
    public decimal Dolares { get; init; }
}
