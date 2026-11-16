using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IDescuentoService
{
    Task<IReadOnlyList<DescuentoDto>> ListarAsync(int empresaId, CancellationToken ct = default);
    Task<IReadOnlyList<DescuentoCalculadoDto>> CalcularAsync(int empresaId, int mes, int anno, CancellationToken ct = default);
    Task<IReadOnlyList<DescuentoAplicadoDto>> AplicarAsync(int empresaId, AplicarDescuentosDto dto, string usuario, CancellationToken ct = default);
    Task<DescuentoQuitadoDto?> QuitarAsync(int empresaId, int descuentoId, string usuario, CancellationToken ct = default);
}
