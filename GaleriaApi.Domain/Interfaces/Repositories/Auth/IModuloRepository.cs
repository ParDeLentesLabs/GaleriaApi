using GaleriaApi.Domain.Entities.Auth;

namespace GaleriaApi.Domain.Interfaces.Repositories.Auth;

public interface IModuloRepository
{
    Task<List<Modulo>> ListarPorRoleAsync(int roleId);
    Task<List<Modulo>> ListarPorUsuarioAsync(int usuarioId);
}
