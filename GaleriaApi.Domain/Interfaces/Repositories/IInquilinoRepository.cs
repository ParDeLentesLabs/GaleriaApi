using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface IInquilinoRepository
{
    Task<IReadOnlyList<Inquilino>> ListarPorEmpresaAsync(int empresaId, CancellationToken cancellationToken);
    Task<Inquilino?> ObtenerPorIdAsync(int inquilinoId, int empresaId, CancellationToken cancellationToken);
    Task<int> CrearAsync(int empresaId, Inquilino inquilino, CancellationToken cancellationToken);
    Task<bool> ActualizarAsync(int empresaId, int inquilinoId, Inquilino inquilino, CancellationToken cancellationToken);
    Task<bool> EliminarAsync(int empresaId, int inquilinoId, CancellationToken cancellationToken);
}
