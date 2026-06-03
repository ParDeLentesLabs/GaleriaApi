namespace GaleriaApi.Application.Dtos;

public sealed class GastoDto
{
    public int MovimientoId { get; init; }
    public string Documento { get; init; } = string.Empty;
    public string Recibo    { get; init; } = string.Empty;
    public DateTime? Fecha  { get; init; }
    public string? DNI      { get; init; }
    public string? Afiliado { get; init; }
    public string? Concepto { get; init; }
    public string? CCodigo  { get; init; }
    public string? Grupo    { get; init; }
    public decimal MontoS   { get; init; }
    public decimal MontoD   { get; init; }
    public string? Moneda   { get; init; }
    public string? Mes      { get; init; }
    public int? Anno        { get; init; }
    public string? Obs      { get; init; }
}
