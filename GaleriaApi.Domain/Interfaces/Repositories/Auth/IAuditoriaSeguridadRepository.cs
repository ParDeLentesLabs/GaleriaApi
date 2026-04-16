namespace GaleriaApi.Domain.Interfaces.Repositories.Auth;

public interface IAuditoriaSeguridadRepository
{
    Task RegistrarAsync(int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle);
    Task<List<(long id, int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle, DateTime fechaUtc)>>
        ListarAsync(int? actorUsuarioId = null, string? accion = null, DateTime? desdeUtc = null, DateTime? hastaUtc = null, int take = 100);
}
