using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IPisoService
{
    Task<IReadOnlyList<PisoDto>> ListarPorEmpresaAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default);
    Task<PisoDto?> ObtenerPorIdAsync(int usuarioId, int empresaId, int pisoId, CancellationToken cancellationToken = default);
    Task<PisoDto> CrearAsync(int usuarioId, int empresaId, PisoCreateRequestDto request, CancellationToken cancellationToken = default);
    Task<PisoDto> ActualizarAsync(int usuarioId, int empresaId, int pisoId, PisoUpdateRequestDto request, CancellationToken cancellationToken = default);
    Task<bool> EliminarAsync(int usuarioId, int empresaId, int pisoId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PisoDto>> CrearRangoAsync(int usuarioId, int empresaId, PisoBatchCreateRequestDto request, CancellationToken cancellationToken = default);
}
