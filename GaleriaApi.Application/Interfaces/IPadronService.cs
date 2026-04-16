using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IPadronService
{
    Task<IReadOnlyList<PadronDto>> ListarPorEmpresaAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default);
}
