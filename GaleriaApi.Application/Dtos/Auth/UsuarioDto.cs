namespace GaleriaApi.Application.Dtos.Auth;

public sealed class UsuarioDto
{
    public int UsuarioId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? Apellido { get; set; }
    public string Email { get; set; } = string.Empty;
    public string? NombreUsuario { get; set; }
    public string? ImagenPerfil { get; set; }
    public string? Telefono { get; set; }
    public string Estado { get; set; } = string.Empty;
    public bool IsSuperAdmin { get; set; }
    public bool IsProtectedSystemUser { get; set; }
    public DateTime FechaCreacion { get; set; }
    public List<string> Roles { get; set; } = [];
    public List<ModuloMenuDto> Menu { get; set; } = [];
    public EmpresaDto? Empresa { get; set; }
}
