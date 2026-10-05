using GaleriaApi.Domain.Entities;
using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IPadronService
{
    Task<IReadOnlyList<PadronDto>> ListarPorEmpresaAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default);
    Task<PadronPagedResponseDto> ListarPaginadoPorEmpresaAsync(
        int usuarioId,
        int empresaId,
        string? busqueda,
        string? piso,
        bool incluirInactivas,
        string? situacion,
        string? orderMode,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
    Task<PadronDto?> ObtenerPendienteAsync(int usuarioId, int empresaId, string puesto, string dni, CancellationToken cancellationToken = default);
    Task<AltaContratoDto> CrearAsync(int usuarioId, int empresaId, PadronSaveDto dto, CancellationToken cancellationToken = default);
    Task<bool> ActualizarAsync(int usuarioId, int empresaId, int padronId, PadronSaveDto dto, CancellationToken cancellationToken = default);
    Task<bool> SincronizarPagoMensualAsync(int usuarioId, int empresaId, int tiendaId, decimal? pagoMensual, string? moneda, CancellationToken cancellationToken = default);
    Task<bool> ActualizarPagoMensualAsync(int usuarioId, int empresaId, int padronId, decimal? pagoMensual, string? moneda, CancellationToken cancellationToken = default);
    /// <summary>Qué pasaría al anular el contrato (N-01): lo que se quita, lo que lo impide y qué queda de la tienda.</summary>
    Task<AnulacionContratoDto?> ResumenAnulacionAsync(int usuarioId, int empresaId, int padronId, CancellationToken cancellationToken = default);

    /// <summary>Anula el contrato con su motivo. Null si no existe.</summary>
    Task<AnulacionRealizada?> AnularAsync(int usuarioId, int empresaId, int padronId, string motivo, string? usuario, CancellationToken cancellationToken = default);
    Task<RenovacionResultadoDto?> RenovarAsync(int usuarioId, int empresaId, int padronId, RenovarContratoDto? dto, string? usuario, CancellationToken cancellationToken = default);

    /// <summary>Genera la deuda de alquiler del contrato: una cuota por mes del plazo.</summary>
    Task<AmpliacionResultadoDto?> AmpliarAsync(int usuarioId, int empresaId, int padronId, AmpliarContratoDto dto, string? usuario, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AmpliacionDto>> ListarAmpliacionesAsync(int usuarioId, int empresaId, int padronId, CancellationToken cancellationToken = default);
    Task<ContratoVigenteDeTiendaDto?> ObtenerVigenteDeTiendaAsync(int usuarioId, int empresaId, string puesto, CancellationToken cancellationToken = default);
    Task<GeneracionCuotasResultadoDto?> GenerarCuotasAsync(int usuarioId, int empresaId, int padronId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PadronGestionItemDto>> ListarParaGestionAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default);
    Task<bool> ActualizarSituacionAsync(int usuarioId, int empresaId, int padronId, string situacion, CancellationToken cancellationToken = default);
}
