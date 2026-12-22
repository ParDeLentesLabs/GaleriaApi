using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface ICobranzaRepository
{
    /// <summary>
    /// Registra un cobro. Devuelve además la moneda y el nombre definitivos: la moneda la
    /// impone el contrato (ALQUILER) o es SOLES (MANTENIMIENTO); el nombre es el del padrón.
    /// </summary>
    Task<(int MovimientoId, string Recibo, string Moneda, string? Afiliado)> RegistrarPagoAsync(
        int empresaId,
        string tienda,
        int reg,
        string grupo,
        decimal monto,
        string moneda,
        decimal tipoCambio,
        decimal montoSoles,
        int? tipoCambioDiaId,
        string? obs,
        string? dni,
        string? afiliado,
        string? piso,
        DateTime? fInicio,
        DateTime? fFinal,
        DateTime? fechaMod,
        string usuario,
        DateTime fecha,
        bool aceptarSinSaldo,
        IReadOnlyList<int>? deudaIds = null,
        IReadOnlyList<PagoCuotaAsignacion>? asignaciones = null,
        CancellationToken cancellationToken = default,
        string? clavePedido = null,
        string? nota = null);

    /// <summary>
    /// Deudas mensuales pendientes de cobro (Movimiento con Recibo IS NULL, Estado=0, Op='I').
    /// Incluye lo ya pagado de cada cuota, para mostrar su saldo cuando hubo pagos parciales.
    /// </summary>
    Task<IReadOnlyList<DeudaPendiente>> ObtenerDeudasPendientesAsync(
        int empresaId,
        string tienda,
        int? reg,
        string grupo,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Cuotas del contrato con su saldo y los pagos que las cubrieron (incluye parciales).
    /// </summary>
    Task<IReadOnlyList<CuotaEstado>> ObtenerCuotasEstadoAsync(
        int empresaId,
        string tienda,
        int? reg,
        string grupo,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Movimiento>> ListarMovimientosAsync(
        int empresaId,
        string tienda,
        string? grupo,
        CancellationToken cancellationToken = default);

    Task<Movimiento?> ObtenerPorReciboAsync(
        int empresaId,
        string recibo,
        CancellationToken cancellationToken = default);

    Task<EgresoCajaMovimiento?> ObtenerEgresoCajaPorReciboAsync(
        int empresaId,
        string recibo,
        CancellationToken cancellationToken = default);

    Task<(int MovimientoId, string Recibo)> GrabarEgresoCajaAsync(
        int empresaId,
        string? recibo,
        DateTime fecha,
        string? codigo,
        string? ccodigo,
        string? dni,
        string? afiliado,
        string? concepto,
        string? grupo,
        decimal monto,
        string moneda,
        int? reg,
        string? obs,
        string usuario,
        bool? efectivo,
        string? cheque,
        string? banco,
        string? ctacte,
        decimal? tipoCambio,
        int? tipoCambioDiaId,
        bool conservarTipoCambio,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Anula un egreso de caja (Estado = 0 y FechaAnu) y deja su registro: quién, cuándo y por qué. Devuelve las filas anuladas
    /// (0 si no hay un egreso vigente con ese número).
    /// </summary>
    Task<int> AnularEgresoCajaAsync(
        int empresaId,
        int usuarioId,
        string recibo,
        string usuario,
        string? motivo,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<EstadoCuentaLinea>> ObtenerEstadoCuentaAsync(
        int empresaId,
        string tienda,
        int reg,
        string grupo,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Estado de cuenta filtrado por DNI (equivalente FoxPro: Ver Alquileres / Ver Deudas del Cliente).
    /// <para>grupo = 'ALQUILER' | 'MANTENIMIENTO'</para>
    /// </summary>
    Task<IReadOnlyList<EstadoCuentaLinea>> ObtenerEstadoCuentaPorDniAsync(
        int empresaId,
        string dni,
        string tienda,
        string grupo,
        bool soloTienda,
        bool incluirAnulados,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// DNI principal (Padron) + DNIs usados en cobros anteriores para la tienda.
    /// </summary>
    Task<(string? DniPrincipal, string? NombrePrincipal, List<(string Dni, string? Nombre)> Otros)>
        ObtenerDnisTiendaAsync(
            int empresaId,
            string tienda,
            CancellationToken cancellationToken = default);

    /// <summary>
    /// Datos para Impresión de Sobre: info del padrón + cobros de ALQUILER para tienda+reg.
    /// </summary>
    Task<SobreData> ObtenerSobreAsync(
        int empresaId,
        string tienda,
        int reg,
        bool incluirAnulados,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Historial de cobros registrados con filtros opcionales.
    /// </summary>
    Task<IReadOnlyList<HistorialCobranzaItem>> ObtenerHistorialAsync(
        int empresaId,
        string? tienda,
        string? piso,
        string? busqueda,
        string? grupo,
        DateTime? fechaDesde,
        DateTime? fechaHasta,
        string? tipoOp = "I",
        string? usuario = null,
        bool incluirAnulados = false,
        string? control = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Control de Cobranza (FoxPro controlu): marca los recibos como revisados con la fecha y la
    /// hora de Lima, o les quita la marca. Devuelve cuántos cambiaron.
    /// </summary>
    Task<int> MarcarControlAsync(
        int empresaId,
        IReadOnlyList<int> movimientoIds,
        bool marcar,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Listado de tiendas con saldo neto de deuda pendiente.
    /// grupo = 'ALQUILER' | 'MANTENIMIENTO' | '' (ambos).
    /// Equivale al botón DEUDORES del FoxPro Cuenta Corriente.
    /// </summary>
    Task<IReadOnlyList<DeudorItem>> ObtenerDeudoresAsync(
        int empresaId,
        string grupo,
        bool incluirPorVencer,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Anula un recibo: marca Estado=0, guarda FechaAnu, deshace sus pagos a cuota, revierte SituacionActual, deja la bandera guardada del
    /// padrón en PENDIENTE si el contrato vuelve a deber y registra quién, cuándo y por qué, todo en una transacción.
    /// Lanza InvalidOperationException si el recibo no existe, ya está anulado o no pertenece a la empresa.
    /// </summary>
    Task<AnulacionRecibo> AnularReciboAsync(
        int empresaId,
        int usuarioId,
        string recibo,
        string usuario,
        string? motivo,
        CancellationToken cancellationToken = default);

    /// <summary>Lo que pasaría si se anula ese recibo (cuotas que se reabren, caja del día). Null si el recibo no existe.</summary>
    Task<ResumenAnulacionRecibo?> ObtenerResumenAnulacionReciboAsync(
        int empresaId,
        string recibo,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Los recibos de cobro anulados de un contrato (de la tienda y, con Reg, de ese Reg), con quién, cuándo y por qué si quedó
    /// registrado y los meses que pagaban. Sin ninguno, lista vacía.
    /// </summary>
    Task<IReadOnlyList<ReciboAnuladoContrato>> ObtenerRecibosAnuladosDeContratoAsync(
        int empresaId,
        string tienda,
        int? reg,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Recibos para reimprimir: el número exacto o, si solo se escribió el número, los de
    /// cualquier serie con ese número. Incluye los anulados (se reimprimen marcados).
    /// </summary>
    Task<IReadOnlyList<ReciboImpresion>> BuscarReciboImpresionAsync(
        int empresaId,
        string numero,
        CancellationToken cancellationToken = default);
}
