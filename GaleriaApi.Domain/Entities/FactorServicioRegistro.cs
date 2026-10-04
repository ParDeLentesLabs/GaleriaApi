namespace GaleriaApi.Domain.Entities;

/// <summary>
/// Un factor (soles por unidad de consumo) guardado para un servicio medido. Se anota cada vez que
/// cambia al guardar lecturas: la pantalla abre con el último y el histórico dice quién lo cambió y cuándo.
/// </summary>
public sealed class FactorServicioRegistro
{
    public int      Id            { get; set; }
    public string   Servicio      { get; set; } = string.Empty;
    public decimal  Factor        { get; set; }
    public string?  Usuario       { get; set; }
    public DateTime FechaRegistro { get; set; }
}
