using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface IConfiguracionGaleriaRepository
{
    Task<ConfiguracionGaleria?> ObtenerPorEmpresaAsync(int empresaId, CancellationToken ct = default);
    Task UpsertAsync(ConfiguracionGaleria config, CancellationToken ct = default);
}
