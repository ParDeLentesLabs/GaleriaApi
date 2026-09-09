namespace GaleriaApi.Application.Dtos;

/// <summary>
/// Resultado de generar la deuda de alquiler de un contrato desde el alta.
/// Se devuelve el desglose completo porque el usuario tiene que poder ver por que
/// no se generaron todas: puede que ya existieran o que cayeran fuera del plazo.
/// </summary>
public sealed class GeneracionCuotasResultadoDto
{
    public int PadronId { get; init; }
    public string Puesto { get; init; } = string.Empty;
    public int? Reg { get; init; }
    public decimal PagoMensual { get; init; }
    public string Moneda { get; init; } = "SOLES";
    public int NumeroMeses { get; init; }

    /// <summary>Cuotas nuevas que quedaron pendientes de cobro.</summary>
    public int Insertadas { get; init; }

    /// <summary>Meses que ya tenian cuota: no se duplican.</summary>
    public int Omitidas { get; init; }

    /// <summary>Meses descartados por caer fuera del periodo del contrato.</summary>
    public int FueraDeContrato { get; init; }

    public decimal TotalGenerado { get; init; }

    public string Mensaje { get; init; } = string.Empty;
}
