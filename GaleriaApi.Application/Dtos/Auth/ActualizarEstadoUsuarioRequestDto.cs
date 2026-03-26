using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos.Auth;

public sealed class ActualizarEstadoUsuarioRequestDto
{
    [Required]
    [MaxLength(50)]
    public string Estado { get; set; } = string.Empty;
}
