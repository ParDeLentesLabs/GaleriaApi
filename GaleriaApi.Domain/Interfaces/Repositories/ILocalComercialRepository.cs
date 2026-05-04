using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface ILocalComercialRepository
{
    Task<IReadOnlyList<LocalComercial>> ListarPorEmpresaAsync(int empresaId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LocalComercial>> ListarPorPisoAsync(int empresaId, int pisoId, CancellationToken cancellationToken = default);
    Task<LocalComercial?> ObtenerPorIdAsync(int tiendaId, CancellationToken cancellationToken = default);
    Task<int> CrearAsync(int empresaId, LocalComercial local, CancellationToken cancellationToken = default);
    Task<bool> ActualizarAsync(int empresaId, int tiendaId, LocalComercial local, CancellationToken cancellationToken = default);
    Task<bool> EliminarAsync(int empresaId, int tiendaId, CancellationToken cancellationToken = default);
    Task<bool> ExisteCodigoAsync(int empresaId, string codigo, int? excludeId, CancellationToken cancellationToken = default);
}
