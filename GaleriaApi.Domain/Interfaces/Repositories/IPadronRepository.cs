using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface IPadronRepository
{
    Task<IReadOnlyList<Padron>> ListarPorEmpresaAsync(int empresaId, CancellationToken cancellationToken = default);
    Task<(IReadOnlyList<Padron> Items, int TotalCount, IReadOnlyList<string> Pisos, IDictionary<string, int> ConteosSituacion)> ListarPaginadoPorEmpresaAsync(
        int empresaId,
        string? busqueda,
        string? piso,
        bool incluirInactivas,
        string? situacion,
        string? orderMode,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
    Task<Padron?> ObtenerPendienteAsync(int empresaId, string puesto, string dni, CancellationToken cancellationToken = default);
    Task<AltaContrato> CrearAsync(int empresaId, PadronSaveModel model, CancellationToken cancellationToken = default);
    Task<bool> ActualizarAsync(int empresaId, int padronId, PadronSaveModel model, CancellationToken cancellationToken = default);
    Task<bool> ActualizarPagoMensualPorTiendaIdAsync(int empresaId, int tiendaId, decimal? pagoMensual, string? moneda, CancellationToken cancellationToken = default);
    Task<bool> ActualizarPagoMensualPorPadronIdAsync(int empresaId, int padronId, decimal? pagoMensual, string? moneda, CancellationToken cancellationToken = default);
    /// <summary>
    /// Lo que pasaría si se anula el contrato: cuotas y cargos que se quitarían, cobros que lo impiden y qué queda de la
    /// tienda (N-01). Null si el contrato no existe.
    /// </summary>
    Task<ResumenAnulacionContrato?> ObtenerResumenAnulacionAsync(int empresaId, int padronId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Anula el contrato en un solo paso, con su registro (quién, cuándo y por qué). Null si no existe.
    /// </summary>
    /// <exception cref="ContratoNoAnulableException">Tiene cobros, pagos a cuenta o descuentos, o ya está anulado.</exception>
    Task<AnulacionRealizada?> AnularAsync(int empresaId, int padronId, string motivo, string? usuario, CancellationToken cancellationToken = default);
    /// <summary>Renueva el contrato: el nuevo queda ACTUAL y el anterior VENCIDO. Null si el contrato no existe.</summary>
    Task<RenovacionRealizada?> RenovarAsync(int empresaId, int padronId, RenovacionSolicitud solicitud, CancellationToken cancellationToken = default);

    /// <summary>Los datos del contrato que hacen falta para armar sus cuotas.</summary>
    Task<AmpliacionRealizada?> AmpliarAsync(int empresaId, int padronId, AmpliacionSolicitud solicitud, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AmpliacionContrato>> ListarAmpliacionesAsync(int empresaId, int padronId, int? ampliacionId = null, CancellationToken cancellationToken = default);
    Task<int> ActivarContratosFuturosAsync(CancellationToken cancellationToken = default);
    Task<ContratoVigenteDeTienda?> ObtenerVigenteDeTiendaAsync(int empresaId, string puesto, CancellationToken cancellationToken = default);
    Task<RenovacionContrato?> ObtenerContratoAsync(int empresaId, int padronId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<(int PadronId, string Puesto, string Nombre, string Situacion, string PisoNombre, int PisoOrden)>> ListarParaGestionAsync(int empresaId, CancellationToken cancellationToken = default);
    Task<bool> ActualizarSituacionAsync(int empresaId, int padronId, string situacion, CancellationToken cancellationToken = default);
}
