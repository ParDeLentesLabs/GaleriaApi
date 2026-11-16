namespace GaleriaApi.Domain.Entities.Auth;

public sealed class Empresa
{
    public int EmpresaId { get; set; }
    public string RazonSocial { get; set; } = string.Empty;
    public string? NombreComercial { get; set; }
    public string? Ruc { get; set; }
    public string? Direccion { get; set; }
    public string? Telefono { get; set; }
    public string? Email { get; set; }
    public string? Logo { get; set; }
    /// <summary>Lugar de la galería en las listas (1 = primera). Lo fija el SuperAdmin en Accesos → Galerías; null va al final.</summary>
    public int? Orden { get; set; }
    public bool Activo { get; set; }
    public DateTime FechaCreacion { get; set; }
    public DateTime? FechaModificacion { get; set; }
}
