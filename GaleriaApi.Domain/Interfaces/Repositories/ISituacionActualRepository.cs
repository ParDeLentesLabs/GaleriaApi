using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface ISituacionActualRepository
{
    Task<IReadOnlyList<SituacionActual>> ListarPorEmpresaAsync(int empresaId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SituacionActual>> ListarPorTiendaAsync(int empresaId, string tienda, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SituacionActual>> ListarRelacionPadronAsync(int empresaId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SituacionActual>> ListarPorRegAsync(int empresaId, int reg, CancellationToken cancellationToken = default);
}
