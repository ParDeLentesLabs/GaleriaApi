using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

/// <summary>Situación Actual de los contratos, calculada al consultarla.</summary>
public interface ISituacionActualRepository
{
    /// <summary>Contratos activos con inquilino, en orden de piso y tienda.</summary>
    Task<IReadOnlyList<SituacionActual>> ListarPorEmpresaAsync(int empresaId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SituacionActual>> ListarPorTiendaAsync(int empresaId, string tienda, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SituacionActual>> ListarRelacionPadronAsync(int empresaId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SituacionActual>> ListarPorRegAsync(int empresaId, int reg, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SituacionActual>> ListarPorPadronIdsAsync(int empresaId, IReadOnlyCollection<int> padronIds, CancellationToken cancellationToken = default);

    /// <summary>Los contratos del cliente y de su tienda, con renovaciones y memorándums; null si el contrato no existe.</summary>
    Task<HistorialContratos?> ObtenerHistorialAsync(int empresaId, int padronId, CancellationToken cancellationToken = default);
}
