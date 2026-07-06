using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IConstanteService
{
    Task<IReadOnlyList<ConstanteDto>> ListarAsync(int empresaId, CancellationToken ct = default);
    Task<ConstanteDto?> ObtenerPorClaveAsync(int empresaId, string clave, CancellationToken ct = default);
    Task<ConstanteDto> ActualizarAsync(int empresaId, string clave, string valor, CancellationToken ct = default);
    Task<ConstanteDto> CrearAsync(int empresaId, CrearConstanteDto dto, CancellationToken ct = default);
    Task<bool> EliminarAsync(int constanteId, int empresaId, CancellationToken ct = default);
}
