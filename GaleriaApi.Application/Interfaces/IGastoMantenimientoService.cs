using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IGastoMantenimientoService
{
    Task<IReadOnlyList<GastoMantenimientoItemDto>> ObtenerPadronAsync(
        int empresaId, int? mes = null, int? anno = null, string? cconcepto = null, CancellationToken ct = default);
    Task<IReadOnlyList<ConceptoMantenimientoDto>> ObtenerConceptosAsync(int empresaId, CancellationToken ct = default);
    Task<int> ObtenerProximoReciboAsync(int empresaId, CancellationToken ct = default);
    Task<IReadOnlyDictionary<string, decimal>> ObtenerMontosMesAnteriorAsync(int empresaId, int mes, int anno, string cconcepto, CancellationToken ct = default);
    Task<GenerarGastoResultadoDto> GenerarDeudaAsync(int empresaId, GenerarGastoMantenimientoDto dto, CancellationToken ct = default);

    Task<IReadOnlyList<PadronLuzItemDto>> ObtenerPadronConLecturasAsync(int empresaId, CancellationToken ct = default);
    Task<int> ActualizarLecturasAsync(int empresaId, ActualizarLecturasDto dto, CancellationToken ct = default);

    Task<IReadOnlyList<PadronAguaItemDto>> ObtenerPadronConLecturasAguaAsync(int empresaId, CancellationToken ct = default);
    Task<int> ActualizarLecturasAguaAsync(int empresaId, ActualizarLecturasDto dto, string usuario, CancellationToken ct = default);
    Task<FactorAguaDto> ObtenerFactorAguaAsync(int empresaId, CancellationToken ct = default);
}
