namespace GaleriaApi.Application.Dtos;

public sealed class GrabarEgresoCajaDto
{
    /// <summary>Motivo para grabar o corregir un egreso en un día con la caja ya cerrada (solo la administración).</summary>
    public string? MotivoCajaCerrada { get; init; }

    public string? Recibo { get; init; }
    public DateTime Fecha { get; init; }
    public string? Codigo { get; init; }
    public string? Ccodigo { get; init; }
    public string? Dni { get; init; }
    public string? Afiliado { get; init; }
    public string? Concepto { get; init; }
    public string? Grupo { get; init; }
    public decimal Monto { get; init; }
    public string Moneda { get; init; } = "Soles";
    public int? Reg { get; init; }
    public string? Obs { get; init; }
    public bool? Efectivo { get; init; }
    public string? Cheque { get; init; }
    public string? Banco { get; init; }
    public string? Ctacte { get; init; }
}