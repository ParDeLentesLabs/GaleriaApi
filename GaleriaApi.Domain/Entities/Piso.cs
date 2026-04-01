namespace GaleriaApi.Domain.Entities;

public sealed class Piso
{
    public int PisoId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public int Numero { get; set; }
    public string? Descripcion { get; set; }
    public bool EsSotano { get; set; }
    public int? TipoSotanoId { get; set; }
    public bool Estado { get; set; }
    public int EmpresaId { get; set; }
    public DateTime FechaCreacion { get; set; }
    public DateTime? FechaModificacion { get; set; }
}
