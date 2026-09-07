using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos.Auth;

/// <summary>Datos editables de un usuario. El rol y las galerias se cambian aparte.</summary>
public sealed class ActualizarUsuarioRequestDto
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

    [MaxLength(20)]
    public string? Telefono { get; set; }
}

/// <summary>
/// Restablecimiento hecho por el administrador supremo. Si no manda una clave, se
/// genera una temporal y se devuelve una sola vez para que se la entregue a la persona.
/// </summary>
public sealed class RestablecerPasswordRequestDto
{
    [MinLength(8)]
    public string? Password { get; set; }
}

/// <summary>El usuario se cambia su propia clave; para eso tiene que saber la actual.</summary>
public sealed class CambiarPasswordRequestDto
{
    [Required]
    public string PasswordActual { get; set; } = string.Empty;

    [Required]
    [MinLength(8)]
    public string PasswordNueva { get; set; } = string.Empty;
}

/// <summary>Resultado de un restablecimiento: la clave temporal solo viaja aqui.</summary>
public sealed class PasswordRestablecidaDto
{
    public int UsuarioId { get; init; }
    public string Email { get; init; } = string.Empty;

    /// <summary>Se rellena solo cuando el sistema genero la clave.</summary>
    public string? PasswordTemporal { get; init; }
}
