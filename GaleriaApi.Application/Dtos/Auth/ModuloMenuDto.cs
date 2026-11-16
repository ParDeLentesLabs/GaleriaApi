namespace GaleriaApi.Application.Dtos.Auth;

public sealed class ModuloMenuDto
{
    public int ModuloId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? Url { get; set; }
    public string? Icono { get; set; }
    public int Orden { get; set; }
    public bool IsClickable { get; set; }
    public List<ModuloMenuDto> SubModulos { get; set; } = [];
}
