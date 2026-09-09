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
    /// <summary>Codigo de cuenta (VA002, AGUA...). Es lo unico que se veia hasta ahora.</summary>
    public string? CConcepto { get; init; }

    /// <summary>Descripcion escrita al generar la deuda. Se guardaba pero no se devolvia.</summary>
    public string? Concepto  { get; init; }
    public string? Mes       { get; init; }
    public int?    Anno      { get; init; }
    public decimal MontoD    { get; init; }
    public string? Moneda    { get; init; }
}
