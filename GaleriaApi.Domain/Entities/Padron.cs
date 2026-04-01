namespace GaleriaApi.Domain.Entities;

public sealed class Padron
{
    public int PadronId { get; set; }
    public int EmpresaId { get; set; }
    public string Puesto { get; set; } = string.Empty;
    public int? Reg { get; set; }
    public int? PisoId { get; set; }
    public string? PisoNombre { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? Situacion { get; set; }
    public string? Ruc { get; set; }
    public string? Dni { get; set; }
    public string? RepresentanteLegal { get; set; }
    public string? Telefono { get; set; }
    public string? CancelaAlquiler { get; set; }
    public string? CancelaMantenimiento { get; set; }
    public string? Upe { get; set; }
    public bool Activo { get; set; }
}
