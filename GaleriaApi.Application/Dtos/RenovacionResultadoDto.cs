namespace GaleriaApi.Application.Dtos;

/// <summary>
/// Contrato creado por una renovacion junto con las cuotas que se generaron para
/// el periodo nuevo, para poder avisar al usuario de la deuda que acaba de aparecer.
/// </summary>
public sealed class RenovacionResultadoDto
{
    public int PadronId { get; init; }
    public int? Reg { get; init; }
    public string Tienda { get; init; } = string.Empty;

    /// <summary>El contrato que se renovó: queda VENCIDO, pero activo para cobrarle lo que deba.</summary>
    public int PadronAnteriorId { get; init; }
    public int? RegAnterior { get; init; }
    public DateTime FechaInicio { get; init; }
    public DateTime FechaFin { get; init; }
    public int NumeroMeses { get; init; }
    public decimal PagoMensual { get; init; }
    public string Moneda { get; init; } = "SOLES";
    public int CuotasGeneradas { get; init; }
    public decimal TotalGenerado { get; init; }

    /// <summary>Se rellena solo si el contrato se creo pero las cuotas no.</summary>
    public string? Aviso { get; init; }

    /// <summary>ACTUAL si ya empezó; FUTURO si empieza después de hoy (el anterior sigue vigente hasta entonces).</summary>
    public string Situacion { get; init; } = "ACTUAL";

    /// <summary>Si el contrato anterior quedó VENCIDO ya (false cuando el nuevo es a futuro).</summary>
    public bool AnteriorCerrado { get; init; } = true;
}
