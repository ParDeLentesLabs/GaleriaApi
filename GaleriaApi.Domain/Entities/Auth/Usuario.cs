namespace GaleriaApi.Domain.Entities.Auth;

public sealed class Usuario
{
    public int UsuarioId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? Apellido { get; set; }
    public string Email { get; set; } = string.Empty;
    public string? EmailNormalizado { get; set; }
    public string? NombreUsuario { get; set; }
    public byte[]? PasswordHash { get; set; }
    public byte[]? PasswordSalt { get; set; }
    public string HashAlgorithm { get; set; } = "PBKDF2";
    public int Iteraciones { get; set; }
    public string? ImagenPerfil { get; set; }
    public string? Telefono { get; set; }
    public string Estado { get; set; } = "Activo";
    public bool IsSuperAdmin { get; set; }
    public bool IsProtectedSystemUser { get; set; }
    public DateTime FechaCreacion { get; set; }
    public int? EmpresaId { get; set; }

    public string? RazonSocial { get; set; }
    public string? NombreComercial { get; set; }
    public string? Ruc { get; set; }
    public string? EmpresaDireccion { get; set; }
    public string? EmpresaTelefono { get; set; }
    public string? EmpresaEmail { get; set; }
    public string? EmpresaLogo { get; set; }
}
