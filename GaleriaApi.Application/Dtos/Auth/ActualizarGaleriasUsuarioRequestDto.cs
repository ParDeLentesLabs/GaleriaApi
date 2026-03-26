using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos.Auth;

public sealed class ActualizarGaleriasUsuarioRequestDto
{
    [Required]
    public List<int> EmpresaIds { get; set; } = [];
}
