namespace GaleriaApi.Application.Dtos.Auth;

public sealed class ModuloAccesoDto
{
    public int ModuloId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public int? ParentModuloId { get; set; }
    public string? Url { get; set; }
    public string? Icono { get; set; }
    public int Orden { get; set; }
    public bool IsClickable { get; set; }
    public bool Habilitado { get; set; }
}
