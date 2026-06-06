using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface ILocalComercialRepository
{
    Task<IReadOnlyList<LocalComercial>> ListarPorEmpresaAsync(int empresaId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LocalComercial>> ListarPorPisoAsync(int empresaId, int pisoId, CancellationToken cancellationToken = default);
    Task<LocalComercial?> ObtenerPorIdAsync(int tiendaId, CancellationToken cancellationToken = default);
    Task<LocalComercial?> ObtenerPorCodigoAsync(int empresaId, string codigo, CancellationToken cancellationToken = default);
    Task<int> CrearAsync(int empresaId, LocalComercial local, CancellationToken cancellationToken = default);
    Task<bool> ActualizarAsync(int empresaId, int tiendaId, LocalComercial local, CancellationToken cancellationToken = default);
    Task<bool> EliminarAsync(int empresaId, int tiendaId, CancellationToken cancellationToken = default);
    Task<bool> ExisteCodigoAsync(int empresaId, string codigo, int? excludeId, CancellationToken cancellationToken = default);

    // Propietarios
    Task<IReadOnlyList<LocalComercialPropietario>> ListarPropietariosAsync(int tiendaId, CancellationToken cancellationToken = default);
    Task<LocalComercialPropietario?> ObtenerPropietarioAsync(int propietarioId, int tiendaId, CancellationToken cancellationToken = default);
    Task<int> AgregarPropietarioAsync(LocalComercialPropietario propietario, CancellationToken cancellationToken = default);
    Task<bool> ActualizarPropietarioAsync(LocalComercialPropietario propietario, CancellationToken cancellationToken = default);
    Task<bool> EliminarPropietarioAsync(int propietarioId, int tiendaId, CancellationToken cancellationToken = default);
}
