using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IImpuestosService
{
    Task<ConstanteImpuestoDto> ObtenerConstantesAsync(int empresaId, CancellationToken ct = default);
    Task<ConstanteImpuestoDto> GuardarConstantesAsync(int empresaId, ActualizarConstanteImpuestoDto dto, CancellationToken ct = default);

    Task<IReadOnlyList<PeriodoImpuestoDto>> ListarPeriodosAsync(int empresaId, CancellationToken ct = default);
    Task<PeriodoImpuestoDto> CrearPeriodoAsync(int empresaId, CrearPeriodoDto dto, CancellationToken ct = default);
    Task<PeriodoImpuestoDto> CerrarPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default);

    /// <summary>Reabre un periodo cerrado para poder recalcularlo.</summary>
    Task<PeriodoImpuestoDto> ReabrirPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default);

    Task<ResumenImpuestoPeriodoDto> GenerarArrendamientoAsync(int periodoId, int empresaId, CancellationToken ct = default);
    Task<ResumenImpuestoPeriodoDto> ObtenerResumenPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default);
    Task<CargarHistoricosResultadoDto> CargarHistoricosAsync(int empresaId, CancellationToken ct = default);
}
