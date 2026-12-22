namespace GaleriaApi.Application.Dtos;

public sealed class RegistrarCobranzaDto
{
    /// <summary>
    /// Clave de este pedido de cobro (la pantalla la crea al abrir el cobro y la repite si reintenta). Con la misma clave
    /// no se graba un segundo recibo: se devuelve el primero (M-01). Opcional: sin ella, el cobro se graba como siempre.
    /// Letras, números y guiones, hasta 64.
    /// </summary>
    public string? ClavePedido { get; init; }

    /// <summary>Motivo para cobrar en un día con la caja ya cerrada (solo la administración). Queda como «caja reabierta».</summary>
    public string? MotivoCajaCerrada { get; init; }

    public string Tienda { get; init; } = string.Empty;
    public int Reg { get; init; }

    /// <summary>"ALQUILER" | "MANTENIMIENTO"</summary>
    public string Grupo { get; init; } = string.Empty;

    /// <summary>Monto en la moneda indicada.</summary>
    public decimal Monto { get; init; }

    /// <summary>"DOLARES" | "SOLES"</summary>
    public string Moneda { get; init; } = "DOLARES";

    /// <summary>
    /// Ya no se usa: el tipo de cambio de un cobro en dólares es el que la oficina cargó ese día
    /// en Mantenimiento → Tipo de Cambio. Se mantiene para no romper a quien todavía lo mande.
    /// </summary>
    public decimal TipoCambio { get; init; }

    /// <summary>
    /// Equivalente en soles cuando el inquilino paga en soles una deuda en dólares; así el cobro
    /// entra a la caja de soles, como en FoxPro. Va en cero si paga en dólares.
    /// </summary>
    public decimal MontoSoles { get; init; }

    public string? Obs { get; init; }

    /// <summary>Nota del recibo (P-03): se guarda y se imprime, como la nota de FoxPro.</summary>
    [System.ComponentModel.DataAnnotations.MaxLength(300, ErrorMessage = "La nota del recibo admite hasta 300 caracteres.")]
    public string? Nota { get; init; }
    public string? Dni { get; init; }
    public string? Inquilino { get; init; }
    public string? Piso { get; init; }
    public DateTime? FInicio { get; init; }
    public DateTime? FFinal { get; init; }

    /// <summary>Para MANTENIMIENTO: fecha del periodo cobrado (mes/año al que corresponde el pago).</summary>
    public DateTime? FechaMod { get; init; }

    /// <summary>
    /// Fecha del recibo. Vacía = hoy en Lima. Otro día solo lo registran el SuperAdmin y el
    /// administrador de galería, y nunca uno futuro.
    /// </summary>
    public DateTime? Fecha { get; init; }

    /// <summary>
    /// Casilla «Aceptar pago sin saldo» (FoxPro Check6): permite cobrar cuando la tienda no
    /// debe nada, como adelanto. Con saldo pendiente nunca se cobra más que el saldo.
    /// </summary>
    public bool AceptarSinSaldo { get; init; }

    /// <summary>
    /// IDs de Movimiento (deudas pendientes) a los que se aplica este pago.
    /// El importe se reparte de la cuota más antigua a la más nueva; si no alcanza para
    /// todas, la última queda parcialmente pagada con su saldo pendiente.
    /// </summary>
    public IReadOnlyList<int>? DeudaIds { get; init; }

    /// <summary>
    /// Importe que se aplica a cada cuota, cuando el cajero lo decide manualmente
    /// (p. ej. pagar 500 de una cuota de 1000). Tiene prioridad sobre <see cref="DeudaIds"/>.
    /// </summary>
    public IReadOnlyList<PagoCuotaDto>? PagosCuota { get; init; }
}

/// <summary>Importe aplicado a una cuota concreta dentro del pago.</summary>
public sealed class PagoCuotaDto
{
    /// <summary>MovimientoId de la cuota.</summary>
    public int DeudaId { get; init; }

    /// <summary>Importe a aplicar a esa cuota, en la moneda del cobro.</summary>
    public decimal Monto { get; init; }
}
