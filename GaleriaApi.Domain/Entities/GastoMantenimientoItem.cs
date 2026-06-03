namespace GaleriaApi.Domain.Entities;

public sealed class GastoMantenimientoItem
{
    public string Puesto       { get; set; } = string.Empty;
    public string PisoNombre   { get; set; } = string.Empty;
    public string Nombre       { get; set; } = string.Empty;
    public decimal Metraje     { get; set; }
    public decimal Varios      { get; set; }
    public string Situacion    { get; set; } = string.Empty;
    public int Reg             { get; set; }
    public string Libre        { get; set; } = string.Empty;
}
