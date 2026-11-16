using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos;

public sealed class PisoBatchCreateRequestDto
{
    // Mismo limite que CK_Piso_Numero en la base: fuera de -10..100 el lote reventaba
    // a mitad de camino con un 500 y dejaba pisos creados a medias.
    [Range(-10, 100, ErrorMessage = "El piso minimo debe estar entre -10 (sotanos) y 100.")]
    public int PisoMinimo { get; init; }

    [Range(-10, 100, ErrorMessage = "El piso maximo debe estar entre -10 (sotanos) y 100.")]
    public int PisoMaximo { get; init; }

    public bool IncluirPlantaBaja { get; init; }

    public int? GaleriaId { get; init; }
}
