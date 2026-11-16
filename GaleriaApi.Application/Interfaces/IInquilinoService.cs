using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IInquilinoService
{
    Task<IReadOnlyList<InquilinoDto>> ListarPorEmpresaAsync(int usuarioId, int empresaId, CancellationToken cancellationToken);
    Task<InquilinoDto?> ObtenerPorIdAsync(int usuarioId, int empresaId, int inquilinoId, CancellationToken cancellationToken);
    Task<int> CrearAsync(int usuarioId, int empresaId, InquilinoSaveDto dto, CancellationToken cancellationToken);
    Task<bool> ActualizarAsync(int usuarioId, int empresaId, int inquilinoId, InquilinoSaveDto dto, CancellationToken cancellationToken);
    Task<bool> EliminarAsync(int usuarioId, int empresaId, int inquilinoId, CancellationToken cancellationToken);
    Task<int> SincronizarDesdePadronAsync(int usuarioId, int empresaId, CancellationToken cancellationToken);
}
