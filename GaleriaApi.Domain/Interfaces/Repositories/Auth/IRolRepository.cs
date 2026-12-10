using GaleriaApi.Domain.Entities.Auth;

namespace GaleriaApi.Domain.Interfaces.Repositories.Auth;

public interface IRolRepository
{
    Task<List<Rol>> ListarAsync();
    Task<Rol?> ObtenerPorIdAsync(int rolId);
    Task<List<Rol>> ListarPorUsuarioAsync(int usuarioId);
    Task AsignarRolAUsuarioAsync(int usuarioId, int rolId);
    /// <summary>Todos los pares usuario-rol en una sola consulta.</summary>
    Task<Dictionary<int, List<string>>> ListarRolesDeTodosAsync();

    /// <summary>true si todos los roles del usuario son de solo lectura.</summary>
    Task<bool> EsSoloLecturaAsync(int usuarioId);

    Task<bool> RevocarRolDeUsuarioAsync(int usuarioId, int rolId);

    // ── Rol por galería (S-30) ──────────────────────────────────────────────────────────────
    // Un rol sin galería vale en todas las de la persona; con galería, solo en esa. Las implementaciones por defecto
    // ignoran la galería (dobles de prueba que no la necesitan).

    /// <summary>Los roles que la persona tiene en esa galería (los suyos de esa galería y los que valen en todas).</summary>
    Task<List<Rol>> ListarPorUsuarioEnGaleriaAsync(int usuarioId, int? empresaId) => ListarPorUsuarioAsync(usuarioId);

    /// <summary>true si todos los roles que tiene en esa galería son de solo lectura.</summary>
    Task<bool> EsSoloLecturaEnGaleriaAsync(int usuarioId, int? empresaId) => EsSoloLecturaAsync(usuarioId);

    /// <summary>Los roles de cada persona en esa galería (sin galería: todos).</summary>
    Task<Dictionary<int, List<string>>> ListarRolesDeTodosEnGaleriaAsync(int? empresaId) => ListarRolesDeTodosAsync();

    /// <summary>Le da el rol en esa galería (null = en todas: solo para SuperAdmin).</summary>
    Task AsignarRolEnGaleriaAsync(int usuarioId, int rolId, int? empresaId) => AsignarRolAUsuarioAsync(usuarioId, rolId);

    /// <summary>
    /// Le quita el rol en esa galería. Si lo tenía para todas sus galerías, lo conserva en <paramref name="otrasGalerias"/>.
    /// </summary>
    Task<bool> RevocarRolEnGaleriaAsync(int usuarioId, int rolId, int empresaId, IReadOnlyCollection<int> otrasGalerias)
        => RevocarRolDeUsuarioAsync(usuarioId, rolId);

    /// <summary>
    /// Después de cambiarle las galerías: quita los roles de las galerías que ya no tiene y, en las nuevas donde no tiene
    /// rol, le da los que tiene en <paramref name="copiarDe"/> (o, si no la tiene, en otra de sus galerías).
    /// </summary>
    Task AjustarRolesAGaleriasAsync(int usuarioId, IReadOnlyCollection<int> galerias, int? copiarDe) => Task.CompletedTask;

    /// <summary>Qué rol tiene en cada galería: (galería o null = todas, nombre del rol).</summary>
    Task<List<(int? EmpresaId, string Rol)>> ListarRolesPorGaleriaAsync(int usuarioId)
        => Task.FromResult(new List<(int? EmpresaId, string Rol)>());
}
