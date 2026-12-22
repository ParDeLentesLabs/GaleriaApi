namespace GaleriaApi.Application.Dtos;

public sealed class MovimientoCajaDto
{
    public string Recibo { get; init; } = string.Empty;
    public DateTime Fecha { get; init; }
    public string Op { get; init; } = string.Empty;
    public string Tienda { get; init; } = string.Empty;
    public string Concepto { get; init; } = string.Empty;
    public string Grupo { get; init; } = string.Empty;
    public decimal MontoS { get; init; }
    public decimal MontoD { get; init; }
    public string Moneda { get; init; } = string.Empty;
    public string? Obs { get; init; }
    public string Afiliado { get; init; } = string.Empty;
    public string Usuario { get; init; } = string.Empty;
    /// <summary>Soles que el recibo metió a la caja (regla única de ingresos, como Movimiento de Caja).</summary>
    public decimal IngresoSoles { get; init; }
    /// <summary>Dólares que el recibo metió a la caja: solo si se pagó en dólares.</summary>
    public decimal IngresoDolares { get; init; }
    /// <summary>Dólares de un recibo en dólares pagado en soles (dato; ya cuentan en <see cref="IngresoSoles"/>).</summary>
    public decimal DolaresEnSoles { get; init; }
}

/// <summary>
/// Movimiento de Caja completo, como <c>saldos.scx</c> / <c>saldo.frx</c> de FoxPro: ingresos
/// (recibos) y salidas (egresos de caja y gastos) con saldo por moneda.
/// </summary>
public sealed class CajaReporteDto
{
    /// <summary>Saldo antes de la fecha inicial (0 si se pidió «saldos anteriores en 0»).</summary>
    public decimal SaldoAnteriorSoles { get; init; }
    public decimal SaldoAnteriorDolares { get; init; }
    public IReadOnlyList<CajaMovimientoDto> Movimientos { get; init; } = [];
}

public sealed class CajaMovimientoDto
{
    public int MovimientoId { get; init; }
    /// <summary>INGRESO (recibo de cobranza) o SALIDA (egreso de caja o gasto).</summary>
    public string Tipo { get; init; } = string.Empty;
    public string Op { get; init; } = string.Empty;
    public string Recibo { get; init; } = string.Empty;
    public DateTime Fecha { get; init; }
    /// <summary>Inquilino del recibo o beneficiario del egreso.</summary>
    public string Nombre { get; init; } = string.Empty;
    /// <summary>Observación (en los egresos, la descripción).</summary>
    public string? Descripcion { get; init; }
    public string Concepto { get; init; } = string.Empty;
    public string Grupo { get; init; } = string.Empty;
    public string Tienda { get; init; } = string.Empty;
    public string Moneda { get; init; } = string.Empty;
    public decimal? TipoCambio { get; init; }
    /// <summary>
    /// Dólares que el inquilino pagó en soles: entran a la caja en soles
    /// (FoxPro: «Soles dolarizados»), no en dólares.
    /// </summary>
    public decimal DolaresEnSoles { get; init; }
    public decimal IngresoSoles { get; init; }
    public decimal SalidaSoles { get; init; }
    public decimal IngresoDolares { get; init; }
    public decimal SalidaDolares { get; init; }
    /// <summary>Anulado: se lista (si se pide) pero no mueve la caja.</summary>
    public bool Anulado { get; init; }
    public string Usuario { get; init; } = string.Empty;
}

public sealed class ReciboAnuladoDto
{
    public string Recibo { get; init; } = string.Empty;
    public DateTime Fecha { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public string Concepto { get; init; } = string.Empty;
    public string Grupo { get; init; } = string.Empty;
    public decimal MontoS { get; init; }
    public decimal MontoD { get; init; }
    public string Moneda { get; init; } = string.Empty;
    public string Afiliado { get; init; } = string.Empty;
    public string Usuario { get; init; } = string.Empty;
    public DateTime? FechaAnulacion { get; init; }
    public int? Reg { get; init; }
    /// <summary>I = recibo de cobranza, EC = egreso de caja.</summary>
    public string Op { get; init; } = string.Empty;
    /// <summary>Fecha y hora de Lima de la anulación; solo la tienen los anulados desde que se lleva el registro (migración 039).</summary>
    public DateTime? FechaHoraAnulacion { get; init; }
    /// <summary>Quién anuló el recibo.</summary>
    public string? AnuladoPor { get; init; }
    /// <summary>Por qué se anuló.</summary>
    public string? Motivo { get; init; }
    /// <summary>Los meses que pagaba el recibo, como «OCTUBRE 2026, NOVIEMBRE 2026»; nulo si no pagaba cuotas. Se completa después de leer las filas.</summary>
    public string? Periodo { get; set; }
    /// <summary>Cuántas cuotas dejó de nuevo por cobrar la anulación (las que el recibo había cerrado); solo con registro de la anulación.</summary>
    public int? CuotasReabiertas { get; init; }
    /// <summary>Cuántos pagos por cuota anuló; solo con registro de la anulación.</summary>
    public int? PagosAnulados { get; init; }
}

public sealed class FechaVencimientoDto
{
    public string Tienda { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public string Piso { get; init; } = string.Empty;
    public DateTime? FechaVencimiento { get; init; }
    public int DiasRestantes { get; init; }
    public string Estado { get; init; } = string.Empty;
    public string? DNI { get; init; }
    public string? Telefono { get; init; }
    /// <summary>Nº de registro del contrato, como el «fecha_ven_c» de FoxPro.</summary>
    public int? Reg { get; init; }
    public DateTime? FechaInicio { get; init; }
    public int? Meses { get; init; }
    public decimal PagoMensual { get; init; }
    public string Moneda { get; init; } = string.Empty;
}

/// <summary>
/// Vencimiento mensual de alquiler («ALQUILERES» de FoxPro fecha_ven): cada cuota o cargo cuyo
/// período vence dentro del horizonte elegido, con su importe por moneda.
/// </summary>
public sealed class VencimientoAlquilerDto
{
    public string Tienda { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public int? Reg { get; init; }
    public string Periodo { get; init; } = string.Empty;
    public DateTime? FechaVencimiento { get; init; }
    public int DiasRestantes { get; init; }
    public decimal Soles { get; init; }
    public decimal Dolares { get; init; }
    public bool Pagado { get; init; }
}

public sealed class DetalleGastoDto
{
    public string Recibo { get; init; } = string.Empty;
    public DateTime Fecha { get; init; }
    public string Documento { get; init; } = string.Empty;
    public string Afiliado { get; init; } = string.Empty;
    public string DNI { get; init; } = string.Empty;
    public string Concepto { get; init; } = string.Empty;
    /// <summary>Caja del gasto: ALQUILER o MANTENIMIENTO.</summary>
    public string Grupo { get; init; } = string.Empty;
    public decimal MontoS { get; init; }
    public decimal MontoD { get; init; }
    public string Moneda { get; init; } = string.Empty;
    public string? Obs { get; init; }
    public string Usuario { get; init; } = string.Empty;
}

public sealed class DeudaMantenimientoDto
{
    public string Tienda { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public string Piso { get; init; } = string.Empty;
    public decimal SaldoSoles { get; init; }
    public decimal SaldoDolares { get; init; }
    public string Concepto { get; init; } = string.Empty;
    public DateTime? FechaVencimiento { get; init; }
}

public sealed class AcumuladoMesDto
{
    public int Anio { get; init; }
    public int Mes { get; init; }
    public string Grupo { get; init; } = string.Empty;
    public decimal TotalSoles { get; init; }
    public decimal TotalDolares { get; init; }
    /// <summary>
    /// Ingresos: dólares de los recibos en dólares que se pagaron en soles. Ya están en <see cref="TotalSoles"/> por
    /// los soles que entraron; van aparte solo como dato. En los egresos queda en 0.
    /// </summary>
    public decimal DolaresEnSoles { get; init; }
    public int Cantidad { get; init; }
}

/// <summary>Egresos acumulados de un concepto (el agrupado por CONCEPTO de FoxPro «acumulado»).</summary>
public sealed class AcumuladoConceptoDto
{
    public string Concepto { get; init; } = string.Empty;
    public string Grupo { get; init; } = string.Empty;
    public decimal TotalSoles { get; init; }
    public decimal TotalDolares { get; init; }
    public int Cantidad { get; init; }
}

/// <summary>
/// P-06/P-07 (10/12/2026): «Deuda y cobranza por mes». Por mes de la cuota y concepto (alquiler, mantenimiento, seguridad,
/// energía, agua…): lo generado, lo descontado, lo cobrado de eso y lo que queda; y lo que entró a caja en el mes por ese
/// concepto (fecha del pago). Con tienda, además, cada cuota del año con sus recibos y la fecha en que se canceló (FoxPro rdeuda).
/// </summary>
public sealed class DeudaCobranzaAnualDto
{
    public int Anio { get; init; }
    public string? Tienda { get; init; }
    public int? Reg { get; init; }
    public string? Grupo { get; init; }
    public IReadOnlyList<DeudaCobranzaMesDto> Meses { get; init; } = [];
    public IReadOnlyList<DeudaCobranzaCuotaDto> Cuotas { get; init; } = [];
}

public sealed class DeudaCobranzaMesDto
{
    public int Mes { get; init; }
    public string Grupo { get; init; } = string.Empty;
    public string Concepto { get; init; } = string.Empty;
    /// <summary>SOLES o DOLARES: nunca se suman juntas.</summary>
    public string Moneda { get; init; } = "SOLES";
    public int Cuotas { get; init; }
    /// <summary>Lo generado: las cuotas de ese mes.</summary>
    public decimal Generado { get; init; }
    public decimal Descontado { get; init; }
    /// <summary>Lo cobrado de las cuotas de ese mes (en cualquier fecha).</summary>
    public decimal Cobrado { get; init; }
    public decimal Saldo { get; init; }
    /// <summary>Lo que entró a caja en ese mes por ese concepto, sea de la cuota que sea (fecha del pago).</summary>
    public decimal CobradoEnElMes { get; init; }
}

public sealed class DeudaCobranzaCuotaDto
{
    public int CuotaId { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public int? Reg { get; init; }
    public string? Inquilino { get; init; }
    public int Mes { get; init; }
    public int Anno { get; init; }
    public string Grupo { get; init; } = string.Empty;
    public string Concepto { get; init; } = string.Empty;
    public string Moneda { get; init; } = "SOLES";
    public DateTime? Vence { get; init; }
    public decimal Importe { get; init; }
    public decimal Pagado { get; init; }
    public decimal Descontado { get; init; }
    public decimal Saldo { get; init; }
    /// <summary>Los recibos que la pagaron (separados por coma).</summary>
    public string? Recibos { get; init; }
    /// <summary>Cuándo quedó cancelada (el último pago, si ya no debe nada).</summary>
    public DateTime? FechaCancelacion { get; init; }
}

