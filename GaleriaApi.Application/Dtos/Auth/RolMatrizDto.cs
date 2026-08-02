namespace GaleriaApi.Application.Dtos.Auth;

public sealed class RolMatrizDto
{
    public int RolId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? Descripcion { get; set; }
    public bool IsSuperAdmin { get; set; }
    public List<int> ModuloIds { get; set; } = [];
}
