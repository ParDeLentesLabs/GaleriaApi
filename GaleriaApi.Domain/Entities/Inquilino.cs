namespace GaleriaApi.Domain.Entities;

public sealed class Inquilino
{
    public int InquilinoId { get; set; }
    public int EmpresaId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? Situacion { get; set; }
    public string? Ruc { get; set; }
    public string? Dni { get; set; }
    public string? Ce { get; set; }
    public string? RepresentanteLegal { get; set; }
    public string? Telefono { get; set; }
    public string? Celular { get; set; }
    public string? Fax { get; set; }
    public string? Direccion { get; set; }
    public string Activo { get; set; } = "S";
    public string? Observaciones { get; set; }
    public DateTime FechaCreacion { get; set; }
    public DateTime? FechaModificacion { get; set; }
}
