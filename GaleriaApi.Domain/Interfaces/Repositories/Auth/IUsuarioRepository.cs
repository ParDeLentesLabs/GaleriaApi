using GaleriaApi.Domain.Entities.Auth;

namespace GaleriaApi.Domain.Interfaces.Repositories.Auth;

public interface IUsuarioRepository
{
    Task<int> InsertarUsuarioAsync(
        string nombre,
        string? apellido,
        string email,
        string emailNormalizado,
        string? nombreUsuario,
        byte[] passwordHash,
        byte[] passwordSalt,
        string hashAlgorithm,
        int iteraciones);

    Task<Usuario?> ObtenerPorEmailONombreUsuarioAsync(string? emailNormalizado, string? nombreUsuario);
    Task<bool> ExistePorEmailAsync(string email);
    Task<Usuario?> ObtenerPorIdAsync(int usuarioId);
    Task<int> ActualizarAsync(int usuarioId, string nombre, string? apellido, string email, string? nombreUsuario, string? telefono, string? estado);
    Task<bool> ActualizarEstadoAsync(int usuarioId, string estado);
    Task<bool> ActualizarPasswordAsync(int usuarioId, byte[] passwordHash, byte[] passwordSalt, string hashAlgorithm, int iteraciones);
    Task<(byte[] Hash, byte[] Salt, int Iteraciones)?> ObtenerCredencialesAsync(int usuarioId);
    Task<bool> ExisteOtroConEmailAsync(int usuarioId, string emailNormalizado);
    Task<List<Usuario>> ListarAsync();
}
