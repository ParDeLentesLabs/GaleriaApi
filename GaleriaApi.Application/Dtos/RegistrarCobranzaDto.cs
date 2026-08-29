namespace GaleriaApi.Application.Dtos;

public sealed class RegistrarCobranzaDto
{
    public string Tienda { get; init; } = string.Empty;
    public int Reg { get; init; }

    /// <summary>"ALQUILER" | "MANTENIMIENTO"</summary>
    public string Grupo { get; init; } = string.Empty;

    /// <summary>Monto en la moneda indicada.</summary>
    public decimal Monto { get; init; }

    /// <summary>"DOLARES" | "SOLES"</summary>
    public string Moneda { get; init; } = "DOLARES";

    /// <summary>Tipo de cambio usado (requerido si Moneda = DOLARES).</summary>
    public decimal TipoCambio { get; init; }

    /// <summary>Equivalente en soles (Monto * TipoCambio cuando Moneda = DOLARES).</summary>
    public decimal MontoSoles { get; init; }

    public string? Obs { get; init; }
    public string? Dni { get; init; }
    public string? Inquilino { get; init; }
    public string? Piso { get; init; }
    public DateTime? FInicio { get; init; }
    public DateTime? FFinal { get; init; }

    /// <summary>Para MANTENIMIENTO: fecha del periodo cobrado (mes/año al que corresponde el pago).</summary>
    public DateTime? FechaMod { get; init; }

    /// <summary>
    /// IDs de Movimiento (deudas pendientes) que se saldan con este pago.
    /// Si se envían, esas filas reciben el número de recibo generado.
    /// </summary>
    public IReadOnlyList<int>? DeudaIds { get; init; }
}
