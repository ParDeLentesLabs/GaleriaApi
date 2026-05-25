namespace GaleriaApi.Application.Dtos;

public sealed class CobranzaResultDto
{
    public int MovimientoId { get; init; }
    public string Recibo { get; init; } = string.Empty;
    public string Tienda { get; init; } = string.Empty;
    public string Grupo { get; init; } = string.Empty;
    public decimal Monto { get; init; }
    public string Moneda { get; init; } = string.Empty;
    public DateTime Fecha { get; init; }
}
