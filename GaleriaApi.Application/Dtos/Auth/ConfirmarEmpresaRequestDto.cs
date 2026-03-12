using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos.Auth;

public sealed class ConfirmarEmpresaRequestDto
{
    public int UsuarioId { get; set; }

    [Range(1, int.MaxValue)]
    public int EmpresaId { get; set; }
}
