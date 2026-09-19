using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos;

/// <summary>
/// Lo que se acuerda al renovar. Todo es opcional: lo que no se envíe se toma del contrato
/// anterior (mismo plazo, mismo pago y empezando el día en que termina), como FoxPro.
/// </summary>
public sealed class RenovarContratoDto
{
    [Range(1, 120)]
    public int? NumeroMeses { get; init; }

    [Range(typeof(decimal), "0.01", "999999.99")]
    public decimal? PagoMensual { get; init; }

    [MaxLength(20)]
    public string? Moneda { get; init; }

    public DateTime? FechaInicio { get; init; }
}
