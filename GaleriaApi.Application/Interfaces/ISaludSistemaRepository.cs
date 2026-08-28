using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface ISaludSistemaRepository
{
    Task<DiskMetricDto> ObtenerDiscoSqlServerAsync(CancellationToken ct = default);
}
