using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface ISituacionActualService
{
    Task<IReadOnlyList<SituacionActualDto>> ListarPorEmpresaAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SituacionActualDto>> ListarPorTiendaAsync(int usuarioId, int empresaId, string tienda, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SituacionActualDto>> ListarRelacionPadronAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SituacionActualDto>> ListarPorRegAsync(int usuarioId, int empresaId, int reg, CancellationToken cancellationToken = default);
    Task<HistorialContratosDto?> ObtenerHistorialAsync(int usuarioId, int empresaId, int padronId, CancellationToken cancellationToken = default);
}
