namespace GaleriaApi.Application.Dtos;

public sealed class CobranzaResultDto
{
    public int MovimientoId { get; init; }
    public string Recibo { get; init; } = string.Empty;
    public string Tienda { get; init; } = string.Empty;
    public string Grupo { get; init; } = string.Empty;
    public decimal Monto { get; init; }
    public string Moneda { get; init; } = string.Empty;
    /// <summary>Nombre del cliente (inquilino) tal como quedó grabado en el recibo.</summary>
    public string? Afiliado { get; init; }
    public DateTime Fecha { get; init; }
}
