namespace GaleriaApi.Domain.Entities;

public sealed class CtaCteLinea
{
    public string  Puesto           { get; init; } = string.Empty;
    public int     Reg              { get; init; }
    public string? Piso             { get; init; }
    public string  CConcepto        { get; init; } = string.Empty;
    public string  Concepto         { get; init; } = string.Empty;
    public string  Grupo            { get; init; } = string.Empty;
    public int     Mes              { get; init; }
    public int     Anno             { get; init; }
    public decimal Monto            { get; init; }
    public string  Moneda           { get; init; } = "SOLES";
    public string  Recibo           { get; init; } = string.Empty;
    public DateTime FechaEmision    { get; init; }
    public DateTime FechaVencimiento { get; init; }
    public string? Obs              { get; init; }
}
