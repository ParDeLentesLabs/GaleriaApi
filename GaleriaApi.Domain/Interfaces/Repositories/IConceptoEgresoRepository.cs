using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface IConceptoEgresoRepository
{
    Task<IReadOnlyList<ConceptoEgreso>> ListarPorEmpresaAsync(int empresaId, CancellationToken ct = default);
    Task<int> CrearAsync(ConceptoEgreso entity, CancellationToken ct = default);
    Task<bool> ActualizarAsync(ConceptoEgreso entity, CancellationToken ct = default);
    Task<bool> EliminarAsync(int conceptoEgresoId, int empresaId, CancellationToken ct = default);
}
