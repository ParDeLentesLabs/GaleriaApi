namespace GaleriaApi.Domain.Interfaces.Repositories.Auth;

public interface IAuditoriaSeguridadRepository
{
    Task RegistrarAsync(int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle);
    Task<List<(long id, int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle, DateTime fechaUtc)>>
        ListarAsync(int? actorUsuarioId = null, string? accion = null, DateTime? desdeUtc = null, DateTime? hastaUtc = null, int take = 100);

    /// <summary>Los cambios de accesos (ACCESOS.*) anotados sobre una entidad, lo más reciente primero (S-33). Sin los ingresos.</summary>
    Task<List<(long id, int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle, DateTime fechaUtc)>>
        ListarDeEntidadAsync(string entidad, string entidadId, int take = 100)
        => Task.FromResult(new List<(long, int?, string, string, string?, string?, DateTime)>());
}
