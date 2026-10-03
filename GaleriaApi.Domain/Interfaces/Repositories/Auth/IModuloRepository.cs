using GaleriaApi.Domain.Entities.Auth;

namespace GaleriaApi.Domain.Interfaces.Repositories.Auth;

public interface IModuloRepository
{
    Task<List<Modulo>> ListarCatalogoAsync();
    Task<List<Modulo>> ListarPorRoleAsync(int roleId);
    Task<List<Modulo>> ListarPorUsuarioAsync(int usuarioId);
    Task<List<int>> ListarModuloIdsPorRolAsync(int roleId);
    Task<Dictionary<int, List<int>>> ListarModuloIdsDeTodosLosRolesAsync();
    Task ReemplazarModulosPorRolAsync(int roleId, IReadOnlyCollection<int> moduloIds);
}
