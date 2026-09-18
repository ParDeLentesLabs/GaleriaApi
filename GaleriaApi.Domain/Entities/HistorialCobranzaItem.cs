namespace GaleriaApi.Domain.Entities;

public sealed class HistorialCobranzaItem
{
    public int      MovimientoId { get; init; }
    public string?  Recibo       { get; init; }
    public DateTime? Fecha       { get; init; }
    public string?  Tienda       { get; init; }
    public string?  Inquilino    { get; init; }
    public string?  Dni          { get; init; }
    public string?  Concepto     { get; init; }
    public string?  Grupo        { get; init; }
    public decimal  Monto        { get; init; }
    public string?  Moneda       { get; init; }
    public string?  Piso         { get; init; }
    public string?  Usuario      { get; init; }
    public bool     Estado       { get; init; }
    public int?     Reg          { get; init; }
    /// <summary>Fecha en que un supervisor dio el recibo por revisado (Control de Cobranza).</summary>
    public DateTime? FechaCon    { get; init; }
    public string?  HoraCon      { get; init; }
    /// <summary>Tipo de cambio del recibo en dólares (si se pagó en soles).</summary>
    public decimal? TipoCambio   { get; init; }
    /// <summary>Soles que entregó el inquilino por un recibo en dólares (0 si pagó en dólares).</summary>
    public decimal  Soles        { get; init; }
    /// <summary>«Neg»: adelanto cobrado sin saldo pendiente.</summary>
    public string?  Neg          { get; init; }
}
