namespace GaleriaApi.Domain.Entities;

/// <summary>Una cuota pendiente que se quita al anular un contrato.</summary>
/// <param name="Grupo">ALQUILER, MANTENIMIENTO… tal como está en la cuota.</param>
/// <param name="Mes">Mes de la cuota (1 a 12), si lo tiene.</param>
public sealed record CuotaPorQuitar(int MovimientoId, string Grupo, int? Mes, int? Anno, decimal Importe, string Moneda);

/// <summary>
/// Lo que hay que saber de un contrato antes de anularlo (N-01): qué cuotas y cargos pendientes se quitarían, si tiene
/// cobros que lo impiden y qué pasaría con la tienda. Lo arma el repositorio con consultas; las reglas están en
/// <c>ReglasAnulacionContrato</c>.
/// </summary>
public sealed class ResumenAnulacionContrato
{
    public int PadronId { get; init; }
    public int? Reg { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public string Inquilino { get; init; } = string.Empty;
    public string Situacion { get; init; } = string.Empty;
    public DateTime? FechaInicio { get; init; }
    public DateTime? FechaFin { get; init; }
    public decimal PagoMensual { get; init; }
    public string Moneda { get; init; } = string.Empty;

    /// <summary>El contrato ya estaba dado de baja o anulado.</summary>
    public bool YaAnulado { get; init; }

    // ── Lo que se quita ─────────────────────────────────────────────────────────────────────────
    /// <summary>Cuotas pendientes (sin cobros, pagos a cuenta ni descuentos): se borran junto con el contrato.</summary>
    public IReadOnlyList<CuotaPorQuitar> Cuotas { get; init; } = [];

    /// <summary>Cargos de la cuenta corriente (mantenimiento, luz, agua) sin cobrar de este contrato.</summary>
    public IReadOnlyList<int> CargosCuentaCorriente { get; init; } = [];

    // ── Lo que lo impide ────────────────────────────────────────────────────────────────────────
    public int RecibosVigentes { get; init; }
    public decimal RecibosSoles { get; init; }
    public decimal RecibosDolares { get; init; }
    public int CuotasCobradas { get; init; }
    public int CuotasConPagoACuenta { get; init; }
    public int CuotasConDescuento { get; init; }

    // ── Contexto de la tienda y del historial ───────────────────────────────────────────────────
    public int Adendas { get; init; }

    /// <summary>Este contrato nació de renovar el contrato con ese Reg.</summary>
    public int? RegRenovadoDe { get; init; }

    /// <summary>Este contrato fue renovado: el contrato con ese Reg es el siguiente.</summary>
    public int? RegRenovadoPor { get; init; }

    /// <summary>Otro contrato vigente o a futuro de la misma tienda (el que quedaría si este se anula).</summary>
    public int? RegOtroContrato { get; init; }
    public string? SituacionOtroContrato { get; init; }
    public DateTime? InicioOtroContrato { get; init; }
}

/// <summary>Si se puede anular y, en palabras para quien opera, por qué no o qué va a pasar.</summary>
public sealed class EvaluacionAnulacion
{
    public bool PuedeAnular { get; init; }
    public IReadOnlyList<string> Impedimentos { get; init; } = [];
    public IReadOnlyList<string> Efectos { get; init; } = [];
}

/// <summary>El contrato ya no se puede anular (tiene cobros) o cambió mientras se decidía.</summary>
public sealed class ContratoNoAnulableException(string message) : InvalidOperationException(message);

/// <summary>Lo que quedó hecho al anular: para el mensaje y para el historial.</summary>
public sealed record AnulacionRealizada(int PadronId, int? Reg, string Tienda, int CuotasQuitadas, int CargosQuitados, decimal TotalSoles, decimal TotalDolares);
