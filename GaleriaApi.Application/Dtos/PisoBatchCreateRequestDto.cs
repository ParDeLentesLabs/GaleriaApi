using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos;

public sealed class PisoBatchCreateRequestDto
{
    [Range(-100, 200)]
    public int PisoMinimo { get; init; }

    [Range(-100, 200)]
    public int PisoMaximo { get; init; }

    public bool IncluirPlantaBaja { get; init; }

    public int? GaleriaId { get; init; }
}
