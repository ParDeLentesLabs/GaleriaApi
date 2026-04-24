using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IPadronService
{
    Task<IReadOnlyList<PadronDto>> ListarPorEmpresaAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default);
    Task<int> CrearAsync(int usuarioId, int empresaId, PadronSaveDto dto, CancellationToken cancellationToken = default);
    Task<bool> ActualizarAsync(int usuarioId, int empresaId, int padronId, PadronSaveDto dto, CancellationToken cancellationToken = default);
    Task<bool> EliminarAsync(int usuarioId, int empresaId, int padronId, CancellationToken cancellationToken = default);
    Task<int?> RenovarAsync(int usuarioId, int empresaId, int padronId, CancellationToken cancellationToken = default);
}
