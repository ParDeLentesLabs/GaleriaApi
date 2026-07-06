namespace GaleriaApi.Domain.Entities;

public sealed class CtaCteFila
{
    public int     Id        { get; init; }
    public string  Recibo    { get; init; } = string.Empty;
    public string  Puesto    { get; init; } = string.Empty;
    public string? Nombre    { get; init; }
    public int?    Reg       { get; init; }
    public string? Piso      { get; init; }
    public string? Grupo     { get; init; }
    public string? CConcepto { get; init; }
    public string? Mes       { get; init; }
    public int?    Anno      { get; init; }
    public decimal MontoD    { get; init; }
    public string? Moneda    { get; init; }
}
