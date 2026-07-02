namespace GaleriaApi.Domain.Entities;

public sealed class ConceptoEgreso
{
    public int ConceptoEgresoId { get; set; }
    public int EmpresaId { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public string Cuenta { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public string Grupo { get; set; } = "ALQUILER";
    public string Tc { get; set; } = "S";
    public bool Activo { get; set; } = true;
    public DateTime FechaCreacion { get; set; }
}
