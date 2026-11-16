using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IConceptoEgresoService
{
    Task<IReadOnlyList<ConceptoEgresoDto>> ListarAsync(int empresaId, CancellationToken ct = default);
    Task<ConceptoEgresoDto> CrearAsync(int empresaId, SaveConceptoEgresoDto dto, CancellationToken ct = default);
    Task<ConceptoEgresoDto?> ActualizarAsync(int empresaId, int id, SaveConceptoEgresoDto dto, CancellationToken ct = default);
    Task<bool> EliminarAsync(int empresaId, int id, CancellationToken ct = default);
}
