namespace GaleriaApi.Domain.Entities;

public sealed record DescuentoProRataFila
{
    public string   Tienda      { get; init; } = string.Empty;
    public int?     Reg         { get; init; }
    public string?  Inquilino   { get; init; }
    public DateTime FechaInicio { get; init; }
    public decimal  MontoMant   { get; init; }
    public decimal  MontoArb    { get; init; }
}
