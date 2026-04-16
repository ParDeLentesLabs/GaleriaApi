using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos.Auth;

public sealed class ActualizarModulosRolRequestDto
{
    [Required]
    public List<int> ModuloIds { get; set; } = [];
}
