namespace GaleriaApi.Domain.Entities;

public sealed class Descuento
{
    public int      DescuentoId    { get; set; }
    public int      EmpresaId      { get; set; }
    public string   Tienda         { get; set; } = string.Empty;
    public int?     Reg            { get; set; }
    public string?  Inquilino      { get; set; }
    public DateTime? FechaInicio   { get; set; }
    public decimal  DescuentoMant  { get; set; }
    public decimal  DescuentoArb   { get; set; }
    public decimal? PagoMensual    { get; set; }
    public decimal? TotalMensual   { get; set; }
    public bool     Activo         { get; set; } = true;
}
