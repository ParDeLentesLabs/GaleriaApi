using GaleriaApi.Domain.Entities.Auth;

namespace GaleriaApi.Domain.Interfaces.Repositories.Auth;

public interface IEmpresaRepository
{
    Task<List<Empresa>> ListarActivasAsync();
    Task<List<Empresa>> ListarPorUsuarioAsync(int usuarioId);
    Task<Empresa?> ObtenerPorIdAsync(int empresaId);
    Task<bool> UsuarioTieneAccesoAsync(int usuarioId, int empresaId);
    Task<bool> AsignarUsuarioAEmpresaAsync(int usuarioId, int empresaId);
    Task<bool> RevocarUsuarioDeEmpresaAsync(int usuarioId, int empresaId);
    Task ReemplazarEmpresasDeUsuarioAsync(int usuarioId, IReadOnlyCollection<int> empresaIds);
}
