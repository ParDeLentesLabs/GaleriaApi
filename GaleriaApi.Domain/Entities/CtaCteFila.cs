namespace GaleriaApi.Domain.Entities;

public sealed class CtaCteFila
{
    public int     Id        { get; init; }
    public string  Recibo    { get; init; } = string.Empty;
    public string  Puesto    { get; init; } = string.Empty;
    public string? Nombre    { get; init; }
    public int?    Reg       { get; init; }
    public string? Piso      { get; init; }
    public string? Grupo     { get; init; }
    /// <summary>Codigo de cuenta (VA002, AGUA...). Es lo unico que se veia hasta ahora.</summary>
    public string? CConcepto { get; init; }

    /// <summary>Descripcion escrita al generar la deuda. Se guardaba pero no se devolvia.</summary>
    public string? Concepto  { get; init; }
    public string? Mes       { get; init; }
    public int?    Anno      { get; init; }
    public decimal MontoD    { get; init; }
    public string? Moneda    { get; init; }

    /// <summary>
    /// Cuota que Cobranza cobra por este cargo. Gastos de Mantenimiento, Energía y Agua escriben
    /// el cargo en CtaCte y además una cuota en Movimiento; Deudas Varias y los cargos heredados
    /// de FoxPro no tienen cuota.
    /// </summary>
    public int?    CuotaId        { get; init; }
    /// <summary>Importe que se cobra de la cuota (puede ser menor que el cargo si tiene descuento).</summary>
    public decimal MontoCuota     { get; init; }
    public decimal Pagado         { get; init; }
    public bool    CuotaCancelada { get; init; }
    public decimal Descontado     { get; init; }
    /// <summary>Recibo con que FoxPro dio por cancelado un cargo heredado.</summary>
    public string? ReciboCan      { get; init; }

    /// <summary>PENDIENTE, SIN_CUOTA, COBRADA, A_CUENTA o CON_DESCUENTO.</summary>
    public string EstadoCobro => CuotaId is null
        ? (ReciboCan is null ? "SIN_CUOTA" : "COBRADA")
        : CuotaCancelada ? "COBRADA"
        : Pagado > 0 ? "A_CUENTA"
        : Descontado > 0 ? "CON_DESCUENTO"
        : "PENDIENTE";

    /// <summary>Solo se borra lo que nadie cobró: un cargo cobrado dejaría el recibo del cliente sin deuda.</summary>
    public bool Eliminable => EstadoCobro is "PENDIENTE" or "SIN_CUOTA";
}

/// <summary>Lo que se deshizo al eliminar cargos de CtaCte.</summary>
public sealed record EliminacionCtaCte(int Eliminados, int CuotasEliminadas, decimal SaldoRevertido);
