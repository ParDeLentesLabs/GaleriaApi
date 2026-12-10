using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos;

public sealed class PisoUpdateRequestDto
{
    [Required]
    [StringLength(200)]
    public string Nombre { get; init; } = string.Empty;

    // La tabla tiene CHECK CK_Piso_Numero entre -10 y 100. Aceptar un rango mas
    // ancho aqui hacia que un numero valido para la API reventara en el INSERT y el
    // usuario viera un 500 en vez de "ese numero de piso no existe".
    [Range(-10, 100, ErrorMessage = "El numero de piso debe estar entre -10 (sotanos) y 100.")]
    public int Numero { get; init; }

    [StringLength(1000)]
    public string? Descripcion { get; init; }

    public bool Activo { get; init; }

    /// <summary>La versión que trajo la ficha al abrirla (S-32). Sin ella se guarda como antes.</summary>
    public long? Version { get; init; }
}
