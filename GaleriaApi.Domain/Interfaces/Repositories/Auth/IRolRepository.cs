using GaleriaApi.Domain.Entities.Auth;

namespace GaleriaApi.Domain.Interfaces.Repositories.Auth;

public interface IRolRepository
{
    Task<List<Rol>> ListarAsync();
    Task<Rol?> ObtenerPorIdAsync(int rolId);
    Task<List<Rol>> ListarPorUsuarioAsync(int usuarioId);
    Task AsignarRolAUsuarioAsync(int usuarioId, int rolId);
    /// <summary>true si todos los roles del usuario son de solo lectura.</summary>
    Task<bool> EsSoloLecturaAsync(int usuarioId);

    Task<bool> RevocarRolDeUsuarioAsync(int usuarioId, int rolId);
}
