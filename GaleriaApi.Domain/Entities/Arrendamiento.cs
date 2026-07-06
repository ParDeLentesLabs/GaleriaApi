namespace GaleriaApi.Domain.Entities;

public sealed class Arrendamiento
{
    public int ArrendamientoId { get; set; }
    public int EmpresaId { get; set; }
    public int PeriodoId { get; set; }
    public string Tienda { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Piso { get; set; } = string.Empty;
    public decimal MontoBruto { get; set; }
    public decimal IGV { get; set; }
    public decimal MontoNeto { get; set; }
    public decimal ImpuestoRenta { get; set; }
    public string Estado { get; set; } = "CALCULADO";
    public DateTime FechaCalculo { get; set; }
}
