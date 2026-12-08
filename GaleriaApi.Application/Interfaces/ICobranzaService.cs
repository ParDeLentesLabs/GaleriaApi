using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface ICobranzaService
{
    /// <param name="puedeElegirFecha">SuperAdmin o administrador de galería: puede registrar
    /// el cobro con otra fecha que hoy.</param>
    Task<CobranzaResultDto> RegistrarPagoAsync(
        int usuarioId,
        int empresaId,
        RegistrarCobranzaDto dto,
        string usuario,
        bool puedeElegirFecha,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MovimientoDto>> ListarMovimientosAsync(
        int usuarioId,
        int empresaId,
        string tienda,
        string? grupo,
        CancellationToken cancellationToken = default);

    Task<MovimientoDto?> ObtenerPorReciboAsync(
        int usuarioId,
        int empresaId,
        string recibo,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<EstadoCuentaLineaDto>> ObtenerEstadoCuentaAsync(
        int usuarioId,
        int empresaId,
        string tienda,
        int reg,
        string grupo,
        CancellationToken cancellationToken = default);

    /// <summary>Estado de cuenta filtrado por DNI (FoxPro: Ver Alquileres / Ver Deudas del Cliente).</summary>
    Task<IReadOnlyList<EstadoCuentaLineaDto>> ObtenerEstadoCuentaPorDniAsync(
        int usuarioId,
        int empresaId,
        string dni,
        string tienda,
        string grupo,
        bool soloTienda,
        bool incluirAnulados,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DniTiendaDto>> ObtenerDnisTiendaAsync(
        int usuarioId,
        int empresaId,
        string tienda,
        CancellationToken cancellationToken = default);

    /// <summary>Datos para Impresión de Sobre (FoxPro legacy).</summary>
    Task<SobreDto> ObtenerSobreAsync(
        int usuarioId,
        int empresaId,
        string tienda,
        int reg,
        bool incluirAnulados,
        CancellationToken cancellationToken = default);

    /// <summary>Marca o desmarca recibos como revisados (Control de Cobranza).</summary>
    Task<int> MarcarControlAsync(
        int usuarioId,
        int empresaId,
        IReadOnlyList<int> movimientoIds,
        bool marcar,
        CancellationToken cancellationToken = default);

    /// <summary>Historial de cobros registrados con filtros opcionales.</summary>
    Task<IReadOnlyList<HistorialCobranzaItemDto>> ObtenerHistorialAsync(
        int usuarioId,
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
    /// Tiendas con saldo neto de deuda pendiente (FoxPro: botón DEUDORES).
    /// grupo = 'ALQUILER' | 'MANTENIMIENTO' | '' (ambos).
    /// </summary>
    Task<IReadOnlyList<DeudorDto>> ObtenerDeudoresAsync(
        int usuarioId,
        int empresaId,
        string grupo,
        bool incluirPorVencer,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deudas mensuales pendientes de cobro para la tienda (Movimiento con Recibo IS NULL).
    /// </summary>
    Task<IReadOnlyList<DeudaPendienteDto>> ObtenerDeudasPendientesAsync(
        int usuarioId,
        int empresaId,
        string tienda,
        int? reg,
        string grupo,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Cuotas del contrato con saldo y pagos aplicados (incluye pagos parciales).
    /// Alimenta el historial impreso en la copia del cliente.
    /// </summary>
    Task<IReadOnlyList<CuotaEstadoDto>> ObtenerCuotasEstadoAsync(
        int usuarioId,
        int empresaId,
        string tienda,
        int? reg,
        string grupo,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Anula un recibo: marca Estado=0, deshace sus pagos a cuota, revierte SituacionActual y registra quién, cuándo y por qué.
    /// El motivo es opcional para el API (una pantalla anterior no lo mandaba); la pantalla lo exige.
    /// Lanza InvalidOperationException si no existe o ya está anulado.
    /// </summary>
    Task<AnulacionResultDto> AnularReciboAsync(
        int usuarioId,
        int empresaId,
        string recibo,
        string usuario,
        string? motivo,
        CancellationToken cancellationToken = default,
        bool esAdministrador = false);

    /// <summary>Qué pasaría al anular el recibo, en palabras para quien opera. Null si el recibo no existe.</summary>
    Task<ResumenAnulacionReciboDto?> ObtenerResumenAnulacionReciboAsync(
        int usuarioId,
        int empresaId,
        string recibo,
        CancellationToken cancellationToken = default);

    /// <summary>Los recibos de cobro anulados de un contrato (tienda y, con Reg, ese Reg).</summary>
    Task<IReadOnlyList<ReciboAnuladoContratoDto>> ObtenerRecibosAnuladosDeContratoAsync(
        int usuarioId,
        int empresaId,
        string tienda,
        int? reg,
        CancellationToken cancellationToken = default);

    /// <summary>Recibos para reimprimir por número (con o sin serie).</summary>
    Task<IReadOnlyList<ReciboImpresionDto>> BuscarReciboImpresionAsync(
        int usuarioId,
        int empresaId,
        string numero,
        CancellationToken cancellationToken = default);
}
