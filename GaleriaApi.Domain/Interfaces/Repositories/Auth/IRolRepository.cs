using GaleriaApi.Domain.Entities.Auth;

namespace GaleriaApi.Domain.Interfaces.Repositories.Auth;

public interface IRolRepository
{
    Task<List<Rol>> ListarAsync();
    Task<Rol?> ObtenerPorIdAsync(int rolId);
    Task<List<Rol>> ListarPorUsuarioAsync(int usuarioId);
    Task AsignarRolAUsuarioAsync(int usuarioId, int rolId);
    Task<bool> RevocarRolDeUsuarioAsync(int usuarioId, int rolId);
}
