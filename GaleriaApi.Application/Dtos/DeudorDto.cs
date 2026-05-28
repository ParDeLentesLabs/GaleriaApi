namespace GaleriaApi.Application.Dtos;

/// <summary>
/// Tienda con saldo neto de deuda pendiente (FoxPro: DEUDORES en Cuenta Corriente).
/// Soles y Dólares son el neto: total_cargos - total_cobros (sin filtro de grupo en cobros).
/// </summary>
public sealed class DeudorDto
{
    public string Puesto { get; init; } = string.Empty;
    public string? Piso { get; init; }
    public string? Nombre { get; init; }
    public decimal Soles { get; init; }
    public decimal Dolares { get; init; }
}
