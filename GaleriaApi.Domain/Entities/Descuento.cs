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
    /// <summary>Mantenimiento del mes de inicio, antes del descuento.</summary>
    public decimal? PagoMensual    { get; set; }
    /// <summary>Mantenimiento del mes de inicio menos el descuento.</summary>
    public decimal? TotalMensual   { get; set; }
    public bool     Activo         { get; set; } = true;
    public bool     Aplicado       { get; set; }
    public int?     Mes            { get; set; }
    public int?     Anno           { get; set; }
    public DateTime? FechaAplicacion { get; set; }
    public string?  Usuario        { get; set; }
}
