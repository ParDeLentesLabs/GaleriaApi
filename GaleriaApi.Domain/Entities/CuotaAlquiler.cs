namespace GaleriaApi.Domain.Entities;

/// <summary>
/// Cuota de alquiler de un contrato con lo que ya se cobró o descontó de ella. Es lo que la
/// pantalla de Deuda de Alquiler muestra al elegir el contrato, como la grilla de FoxPro
/// (alquiler.scx), para corregir el cronograma sin tocar lo que ya se cobró.
/// </summary>
public sealed class CuotaAlquiler
{
    public int       Id               { get; init; }
    public string    Tienda           { get; init; } = string.Empty;
    public int?      Reg              { get; init; }
    public int?      Mes              { get; init; }
    public int?      Anno             { get; init; }
    public DateTime? FechaVencimiento { get; init; }
    public DateTime? Desde            { get; init; }
    public DateTime? Hasta            { get; init; }
    public string    Moneda           { get; init; } = "SOLES";
    public decimal   Importe          { get; init; }
    public decimal   Pagado           { get; init; }
    public decimal   Descontado       { get; init; }
    public bool      Cancelada        { get; init; }
    public string?   Recibo           { get; init; }

    /// <summary>PENDIENTE, A_CUENTA, CON_DESCUENTO o COBRADA.</summary>
    public string EstadoCobro => Cancelada || Recibo is not null ? "COBRADA"
        : Pagado > 0 ? "A_CUENTA"
        : Descontado > 0 ? "CON_DESCUENTO"
        : "PENDIENTE";

    /// <summary>
    /// Solo se corrige o borra lo que nadie cobró ni descontó: cambiar una cuota con pagos
    /// dejaría recibos emitidos que no cuadran con la deuda.
    /// </summary>
    public bool Modificable => EstadoCobro == "PENDIENTE";
}

/// <summary>Corrección de una cuota de alquiler pendiente (cambio de renta, de moneda o de vencimiento).</summary>
public sealed record CuotaAlquilerCambio(int Id, decimal Importe, string Moneda, DateTime FechaVencimiento);
