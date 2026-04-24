using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface IMemorandumRepository
{
    Task<int> ObtenerSiguienteNumeroAsync(int empresaId, int anio, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MemorandumPreviewItem>> ListarPreviewAsync(
        int empresaId,
        decimal r3Desde,
        decimal r3Hasta,
        bool soloEstadoSaldo,
        bool agruparSaldosVencidos,
        CancellationToken cancellationToken = default);
}
