namespace GaleriaApi.Application.Dtos;

public sealed class AnulacionResultDto
{
    public string  Recibo  { get; init; } = string.Empty;
    public string  Tienda  { get; init; } = string.Empty;
    public string? Grupo   { get; init; }
    public decimal? Monto  { get; init; }
    public string? Moneda  { get; init; }
    public string  Mensaje { get; init; } = string.Empty;

    /// <summary>Cuotas que estaban cerradas y vuelven a deberse con la anulación.</summary>
    public int CuotasReabiertas { get; init; }

    /// <summary>El motivo que quedó registrado (null si no se mandó uno).</summary>
    public string? Motivo { get; init; }
}
