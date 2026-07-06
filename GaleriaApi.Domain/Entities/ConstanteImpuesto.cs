namespace GaleriaApi.Domain.Entities;

public sealed class ConstanteImpuesto
{
    public int ConstanteImpuestoId { get; set; }
    public int EmpresaId { get; set; }
    public decimal PorcentajeRenta { get; set; } = 5.00m;
    public decimal PorcentajeIGV { get; set; } = 18.00m;
    public decimal UIT { get; set; } = 5150.00m;
    public decimal TasaRetencion { get; set; } = 3.00m;
    public string Observacion { get; set; } = string.Empty;
    public DateTime FechaModificacion { get; set; }
}
