using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IMemorandumService
{
    Task<int> ObtenerSiguienteNumeroAsync(int usuarioId, int empresaId, int anio, CancellationToken cancellationToken = default);
    Task<MemorandumPreviewResponseDto> ObtenerPreviewAsync(int usuarioId, int empresaId, MemorandumPreviewRequestDto request, CancellationToken cancellationToken = default);
}
