namespace GaleriaApi.Domain.Entities;

// El historial de un cliente o de una tienda: todo lo que pasó con ella en un solo lugar (contratos, cobros, cuotas,
// descuentos, memorándums). Son datos de lectura: no cambian nada.

/// <summary>Una persona o empresa que alquila (o alquiló) en la galería, tal como sale en la búsqueda.</summary>
/// <param name="Clave">I:id de su ficha, D:dni, R:ruc o N:nombre (la misma clave de las cartas de los memorándums).</param>
public sealed record HistorialPersonaResumen(
    string Clave, string Nombre, string? Documento, int Contratos, int Vigentes, string Tiendas);

/// <summary>Una tienda tal como sale en la búsqueda.</summary>
public sealed record HistorialTiendaResumen(
    string Codigo, string? Piso, string? Nombre, string Situacion, string? OcupadaPor, int Contratos);

public sealed record HistorialBusqueda(
    IReadOnlyList<HistorialPersonaResumen> Personas, IReadOnlyList<HistorialTiendaResumen> Tiendas);

/// <summary>Un contrato de la persona o de la tienda, incluidos los vencidos, los anulados y los dados de baja.</summary>
public sealed record HistorialContrato
{
    public int PadronId { get; init; }
    public int? Reg { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public string? Piso { get; init; }
    public string Inquilino { get; init; } = string.Empty;
    public string? Documento { get; init; }

    /// <summary>La clave de la persona (para abrir su historial desde la tienda).</summary>
    public string ClavePersona { get; init; } = string.Empty;

    /// <summary>ACTUAL, FUTURO, VENCIDO, INACTIVO, ANULADO o DADO DE BAJA (ver <c>HistorialPersonas.EstadoDe</c>).</summary>
    public string Estado { get; init; } = string.Empty;

    public DateTime? Inicio { get; init; }
    public DateTime? Fin { get; init; }
    public int? Meses { get; init; }
    public decimal PagoMensual { get; init; }
    public string Moneda { get; init; } = string.Empty;
    public int Adendas { get; init; }
    public int? RenovadoDe { get; init; }
    public int? RenovadoPor { get; init; }
    public DateTime? AnuladoEl { get; init; }
    public string? AnuladoPor { get; init; }
    public string? MotivoAnulacion { get; init; }

    // Lo que movió este contrato (se calcula con sus recibos y cuotas, por tienda y Reg).
    public decimal CobradoSoles { get; init; }
    public decimal CobradoDolares { get; init; }
    public decimal PendienteSoles { get; init; }
    public decimal PendienteDolares { get; init; }
}

/// <summary>
/// Un recibo cobrado (o anulado). Los importes de «ingreso» son los que entraron a la caja, con la regla única de ingresos. De los anulados
/// desde que se lleva el registro de la anulación (migración 039) también se sabe cuándo (hora de Lima), quién y por qué.
/// </summary>
public sealed record HistorialRecibo(
    int MovimientoId,
    DateTime Fecha,
    string Numero,
    string Tienda,
    int? Reg,
    string Grupo,
    string Concepto,
    decimal Monto,
    string Moneda,
    decimal IngresoSoles,
    decimal IngresoDolares,
    bool Anulado,
    DateTime? FechaAnulacion,
    string? Cajero,
    string? Cliente,
    string? Observacion,
    DateTime? AnuladoEl = null,
    string? AnuladoPor = null,
    string? MotivoAnulacion = null);

/// <summary>Una cuota generada (alquiler, mantenimiento…): cobrada, a cuenta o pendiente.</summary>
public sealed record HistorialCuota(
    int CuotaId,
    string Tienda,
    int? Reg,
    string Grupo,
    string Concepto,
    int? Mes,
    int? Anno,
    DateTime? Vence,
    decimal Importe,
    decimal Pagado,
    decimal Descontado,
    string Moneda,
    bool Cancelada,
    string? Recibo,
    bool Vencida)
{
    /// <summary>Lo que falta cobrar: nada si ya está cancelada.</summary>
    public decimal Saldo => Cancelada ? 0m : Math.Max(0m, Importe - Pagado - Descontado);

    /// <summary>PAGADA, PARCIAL (con pagos a cuenta), VENCIDA o PENDIENTE.</summary>
    public string Estado => Cancelada ? "PAGADA" : Pagado > 0m && Saldo > 0m ? "PARCIAL" : Vencida ? "VENCIDA" : "PENDIENTE";
}

/// <summary>Un descuento por inicio de contrato (a mitad de mes) de la tienda.</summary>
public sealed record HistorialDescuento(
    int DescuentoId,
    string Tienda,
    int? Reg,
    string? Inquilino,
    DateTime? FechaInicio,
    decimal DescuentoMantenimiento,
    decimal DescuentoArbitrios,
    decimal Total,
    bool Vigente,
    bool Aplicado,
    int? Mes,
    int? Anno,
    DateTime? FechaAplicacion,
    string? Usuario);

public sealed record HistorialMemorandum(
    int MemorandumEmisionId,
    string Numero,
    string Tipo,
    DateTime Fecha,
    string? Periodo,
    string? Tiendas,
    decimal TotalSoles,
    decimal TotalDolares);

/// <summary>Lo cobrado en un año (lo que entró a la caja, por moneda).</summary>
public sealed record HistorialAnual(int Anno, int Recibos, decimal Soles, decimal Dolares);

public sealed class HistorialResumen
{
    public int Contratos { get; init; }

    /// <summary>Contratos ACTUAL o FUTURO.</summary>
    public int Vigentes { get; init; }

    public int Anulados { get; init; }
    public int Recibos { get; init; }
    public int RecibosAnulados { get; init; }
    public decimal CobradoSoles { get; init; }
    public decimal CobradoDolares { get; init; }
    public int CuotasPendientes { get; init; }
    public decimal PendienteSoles { get; init; }
    public decimal PendienteDolares { get; init; }
    public decimal VencidoSoles { get; init; }
    public decimal VencidoDolares { get; init; }

    /// <summary>
    /// Cuotas por cobrar cuyo contrato ya no existe (se borró antes de que hubiera anulación con registro) o está anulado:
    /// siguen sumando como deuda y conviene revisarlas.
    /// </summary>
    public int CuotasHuerfanas { get; init; }

    /// <summary>Recibos de la tienda que no dicen a qué contrato pertenecen (sin número de contrato o de uno que no está).</summary>
    public int RecibosSinContrato { get; init; }
}

public sealed class HistorialPersona
{
    public string Clave { get; init; } = string.Empty;
    public int? InquilinoId { get; init; }
    public string Nombre { get; init; } = string.Empty;
    public string? Dni { get; init; }
    public string? Ruc { get; init; }
    public string? Ce { get; init; }
    public string? RepresentanteLegal { get; init; }
    public string? Telefono { get; init; }
    public string? Celular { get; init; }
    public string? Direccion { get; init; }
    public string? Observaciones { get; init; }
    public HistorialResumen Resumen { get; init; } = new();
    public IReadOnlyList<HistorialContrato> Contratos { get; init; } = [];
    public IReadOnlyList<HistorialRecibo> Recibos { get; init; } = [];
    public IReadOnlyList<HistorialCuota> Cuotas { get; init; } = [];
    public IReadOnlyList<HistorialDescuento> Descuentos { get; init; } = [];
    public IReadOnlyList<HistorialMemorandum> Memorandums { get; init; } = [];
    public IReadOnlyList<HistorialAnual> PorAnno { get; init; } = [];
}

public sealed class HistorialTienda
{
    public string Codigo { get; init; } = string.Empty;
    public string? Piso { get; init; }
    public string? Nombre { get; init; }
    public decimal? Metraje { get; init; }

    /// <summary>ACTUAL, FUTURO, VENCIDO o LIBRE: cómo está la tienda hoy.</summary>
    public string Situacion { get; init; } = string.Empty;

    public string? OcupadaPor { get; init; }
    public string? ClaveOcupante { get; init; }
    public HistorialResumen Resumen { get; init; } = new();
    public IReadOnlyList<HistorialContrato> Contratos { get; init; } = [];
    public IReadOnlyList<HistorialRecibo> Recibos { get; init; } = [];
    public IReadOnlyList<HistorialCuota> Cuotas { get; init; } = [];
    public IReadOnlyList<HistorialDescuento> Descuentos { get; init; } = [];
    public IReadOnlyList<HistorialMemorandum> Memorandums { get; init; } = [];
    public IReadOnlyList<HistorialAnual> PorAnno { get; init; } = [];
}
