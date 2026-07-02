namespace GaleriaApi.Application.Dtos;

public sealed class DescuentoDto
{
    public int      Id             { get; set; }
    public string   Tienda         { get; set; } = string.Empty;
    public int?     Reg            { get; set; }
    public string?  Inquilino      { get; set; }
    public string?  FechaInicio    { get; set; }
    public decimal  DescuentoMant  { get; set; }
    public decimal  DescuentoArb   { get; set; }
    public decimal  Total          { get; set; }
    public decimal? PagoMensual    { get; set; }
    public decimal? TotalMensual   { get; set; }
    public bool     Activo         { get; set; }
}

public sealed class DescuentoCalculadoDto
{
    public string  Tienda          { get; init; } = string.Empty;
    public int?    Reg             { get; init; }
    public string? Inquilino       { get; init; }
    public string? FechaInicio     { get; init; }
    public int     DiasAnticipados { get; init; }
    public int     DiasMes         { get; init; }
    public decimal MontoMant       { get; init; }
    public decimal MontoArb        { get; init; }
    public decimal TotalMensual    { get; init; }
    public decimal DescuentoMant   { get; init; }
    public decimal DescuentoArb    { get; init; }
    public decimal TotalDescuento  { get; init; }
    public decimal PagoNeto        { get; init; }
}

public sealed class GrabarDescuentosDto
{
    public List<DescuentoCalculadoDto> Filas { get; init; } = [];
}

public sealed class SaveDescuentoDto
{
    public string   Tienda         { get; set; } = string.Empty;
    public int?     Reg            { get; set; }
    public string?  Inquilino      { get; set; }
    public string?  FechaInicio    { get; set; }
    public decimal  DescuentoMant  { get; set; }
    public decimal  DescuentoArb   { get; set; }
    public decimal? PagoMensual    { get; set; }
    public decimal? TotalMensual   { get; set; }
    public bool     Activo         { get; set; } = true;
}
