using GaleriaApi.Domain.Entities.Auth;

namespace GaleriaApi.Domain.Interfaces.Repositories.Auth;

public interface IModuloRepository
{
    Task<List<Modulo>> ListarCatalogoAsync();
    Task<List<Modulo>> ListarPorRoleAsync(int roleId);
    Task<List<Modulo>> ListarPorUsuarioAsync(int usuarioId);

    /// <summary>Los módulos de los roles que la persona tiene en esa galería (S-30).</summary>
    Task<List<Modulo>> ListarPorUsuarioEnGaleriaAsync(int usuarioId, int? empresaId) => ListarPorUsuarioAsync(usuarioId);
    Task<List<int>> ListarModuloIdsPorRolAsync(int roleId);
    Task<Dictionary<int, List<int>>> ListarModuloIdsDeTodosLosRolesAsync();
    Task ReemplazarModulosPorRolAsync(int roleId, IReadOnlyCollection<int> moduloIds);
}
