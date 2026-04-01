using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface IPisoRepository
{
    Task<IReadOnlyList<Piso>> ListarPorEmpresaAsync(int empresaId, CancellationToken cancellationToken = default);
    Task<Piso?> ObtenerPorIdAsync(int pisoId, CancellationToken cancellationToken = default);
    Task<int> CrearAsync(Piso piso, CancellationToken cancellationToken = default);
    Task<bool> ActualizarAsync(Piso piso, CancellationToken cancellationToken = default);
    Task<bool> EliminarAsync(int pisoId, int empresaId, CancellationToken cancellationToken = default);
    Task<bool> ExisteNumeroAsync(int empresaId, int numero, int? excluirPisoId = null, CancellationToken cancellationToken = default);
    Task<bool> ExisteNumeroEnRangoAsync(int empresaId, int minimo, int maximo, bool incluirPlantaBaja, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Piso>> CrearRangoAsync(int empresaId, int minimo, int maximo, bool incluirPlantaBaja, CancellationToken cancellationToken = default);
}
