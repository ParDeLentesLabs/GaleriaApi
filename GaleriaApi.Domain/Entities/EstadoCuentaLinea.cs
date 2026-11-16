namespace GaleriaApi.Domain.Entities;

public sealed class EstadoCuentaLinea
{
    public string Op { get; init; } = string.Empty;   // "E"=cargo, "S"=cobro
    public string Tienda { get; init; } = string.Empty;
    public string? Recibo { get; init; }
    public DateTime? Fecha { get; init; }
    public string? Concepto { get; init; }
    public int? Mes { get; init; }
    public int? Anno { get; init; }
    public decimal Monto { get; init; }
    public string? Moneda { get; init; }
    public string? Piso { get; init; }
    public DateTime? FInicio { get; init; }
    public DateTime? FFinal { get; init; }
    /// <summary>Cobro anulado (solo viene si se pidieron los anulados): se muestra, pero no suma.</summary>
    public bool Anulado { get; init; }
}
