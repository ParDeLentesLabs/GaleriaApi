using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IDeudaService
{
    /// <summary>Genera las cuotas de alquiler. Devuelve insertadas y omitidas por duplicado.</summary>
    Task<(int Insertadas, int Omitidas, int FueraDeContrato)> GenerarDeudasAlquilerAsync(int usuarioId, int empresaId, GenerarDeudasDto dto, CancellationToken cancellationToken = default);
    Task<int> GenerarDeudasVariasAsync(int empresaId, GenerarDeudasVariasDto dto, CancellationToken cancellationToken = default);
    Task<int> GenerarArbitriosAsync(int empresaId, GenerarArbitriosDto dto, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CtaCteFilaDto>> BuscarCtaCteRangoAsync(int empresaId, string reciboDesde, string reciboHasta, CancellationToken cancellationToken = default);
    Task<int> EliminarCtaCteAsync(int empresaId, IReadOnlyList<int> ids, CancellationToken cancellationToken = default);
}
