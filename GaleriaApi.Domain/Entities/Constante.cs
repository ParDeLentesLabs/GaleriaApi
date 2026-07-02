namespace GaleriaApi.Domain.Entities;

public sealed class Constante
{
    public int ConstanteId { get; set; }
    public int EmpresaId { get; set; }
    public string Clave { get; set; } = string.Empty;
    public string Valor { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public string Grupo { get; set; } = "GENERAL";
    public DateTime FechaModificacion { get; set; }
}
