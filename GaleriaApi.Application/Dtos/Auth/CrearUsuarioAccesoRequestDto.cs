using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos.Auth;

public sealed class CrearUsuarioAccesoRequestDto
{
    [Required]
    [MaxLength(100)]
    public string Nombre { get; set; } = string.Empty;

    [MaxLength(100)]
    public string? Apellido { get; set; }

    [Required]
    [EmailAddress]
    [MaxLength(250)]
    public string Email { get; set; } = string.Empty;

    [MaxLength(100)]
    public string? NombreUsuario { get; set; }

    [Required]
    [MinLength(8)]
    public string Password { get; set; } = string.Empty;

    [MaxLength(20)]
    public string? Telefono { get; set; }

    [Required]
    [Range(1, int.MaxValue)]
    public int RolId { get; set; }

    public List<int> EmpresaIds { get; set; } = [];
}