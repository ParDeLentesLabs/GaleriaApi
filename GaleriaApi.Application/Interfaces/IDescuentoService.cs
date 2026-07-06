using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IDescuentoService
{
    Task<IReadOnlyList<DescuentoDto>> ListarAsync(int empresaId, CancellationToken ct = default);
    Task<int> CrearAsync(int empresaId, SaveDescuentoDto dto, CancellationToken ct = default);
    Task ActualizarAsync(int id, int empresaId, SaveDescuentoDto dto, CancellationToken ct = default);
    Task EliminarAsync(int id, int empresaId, CancellationToken ct = default);
    Task<IReadOnlyList<DescuentoCalculadoDto>> CalcularAsync(int empresaId, int mes, int anno, CancellationToken ct = default);
    Task<int> GrabarAsync(int empresaId, GrabarDescuentosDto dto, CancellationToken ct = default);
}
