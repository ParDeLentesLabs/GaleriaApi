using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface ISerieReciboService
{
    Task<IReadOnlyList<SerieReciboDto>> ListarAsync(int empresaId, CancellationToken ct = default);
    Task<SerieReciboDto> CrearAsync(int empresaId, CrearSerieReciboDto dto, CancellationToken ct = default);
    Task<SerieReciboDto?> ActualizarAsync(int empresaId, int serieId, ActualizarSerieReciboDto dto, CancellationToken ct = default);
    Task<bool> EliminarAsync(int serieId, int empresaId, CancellationToken ct = default);
}
