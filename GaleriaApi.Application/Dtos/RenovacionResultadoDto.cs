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
}
