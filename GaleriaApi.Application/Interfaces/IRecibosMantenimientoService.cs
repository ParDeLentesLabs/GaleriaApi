using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IRecibosMantenimientoService
{
    Task<CuadroMantenimientoDto> ObtenerCuadroAsync(int usuarioId, int empresaId, int mes, int anno, CancellationToken cancellationToken = default);
}
