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

    /// <summary>La cuenta quedó bloqueada por intentos fallidos y solo un SuperAdmin la desbloquea.</summary>
    public bool Bloqueada { get; set; }

    /// <summary>Si es futuro, la cuenta está bloqueada por unos minutos.</summary>
    public DateTimeOffset? BloqueadaHasta { get; set; }

    public DateTime? UltimoIngresoUtc { get; set; }

    /// <summary>
    /// Para un administrador de galería: la persona trabaja además en otra galería y solo un SuperAdmin cambia sus
    /// accesos (S-29/S-30). La ve en la lista, pero no la cambia.
    /// </summary>
    public bool LaAdministraSuperAdmin { get; set; }
}
