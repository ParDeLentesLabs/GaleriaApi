using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface IDescuentoRepository
{
    Task<IReadOnlyList<Descuento>> ListarPorEmpresaAsync(int empresaId, CancellationToken ct = default);
    Task<Descuento?> ObtenerPorIdAsync(int id, int empresaId, CancellationToken ct = default);
    Task<int> CrearAsync(Descuento descuento, CancellationToken ct = default);
    Task ActualizarAsync(Descuento descuento, CancellationToken ct = default);
    Task EliminarAsync(int id, int empresaId, CancellationToken ct = default);
    Task<IReadOnlyList<DescuentoProRataFila>> CalcularProRataAsync(int empresaId, int mes, int anno, CancellationToken ct = default);
    Task<int> GrabarLoteProRataAsync(int empresaId, IReadOnlyList<Descuento> filas, CancellationToken ct = default);
}
