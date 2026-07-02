using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface IDeudaRepository
{
    Task<int> GenerarLoteAsync(int empresaId, IReadOnlyList<DeudaLinea> lineas, CancellationToken cancellationToken = default);
    Task<int> GenerarCtaCteAsync(int empresaId, IReadOnlyList<CtaCteLinea> lineas, CancellationToken cancellationToken = default);
    Task<int> ObtenerProximoReciboCtaCteAsync(int empresaId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CtaCteFila>> BuscarCtaCteRangoAsync(int empresaId, string reciboDesde, string reciboHasta, CancellationToken cancellationToken = default);
    Task<int> EliminarCtaCteAsync(int empresaId, IReadOnlyList<int> ids, CancellationToken cancellationToken = default);
}
