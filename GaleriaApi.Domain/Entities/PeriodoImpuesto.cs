namespace GaleriaApi.Domain.Entities;

public sealed class PeriodoImpuesto
{
    public int PeriodoId { get; set; }
    public int EmpresaId { get; set; }
    public int Anio { get; set; }
    public int Mes { get; set; }
    public string Descripcion { get; set; } = string.Empty;
    public string Estado { get; set; } = "ABIERTO";
    public DateTime FechaCreacion { get; set; }
    public DateTime? FechaCierre { get; set; }
}
