using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface IImpuestosRepository
{
    // Constantes impuesto
    Task<ConstanteImpuesto?> ObtenerConstantesAsync(int empresaId, CancellationToken ct = default);
    Task<int> GuardarConstantesAsync(ConstanteImpuesto entity, CancellationToken ct = default);

    // Periodos
    Task<IReadOnlyList<PeriodoImpuesto>> ListarPeriodosAsync(int empresaId, CancellationToken ct = default);
    Task<PeriodoImpuesto?> ObtenerPeriodoAsync(int empresaId, int anio, int mes, CancellationToken ct = default);
    Task<int> InsertarPeriodoAsync(PeriodoImpuesto periodo, CancellationToken ct = default);
    Task<int> CerrarPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default);
    Task<int> ReabrirPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default);

    // Arrendamiento
    Task<IReadOnlyList<Arrendamiento>> ListarArrendamientoAsync(int periodoId, int empresaId, CancellationToken ct = default);
    /// <summary>
    /// Recalcula el arrendamiento del periodo a partir del alquiler devengado por tienda
    /// (cuotas del sistema web y cargos históricos de CtaCte), expresado en soles.
    /// </summary>
    Task GenerarArrendamientoAsync(int periodoId, int empresaId, decimal porcentajeRenta, decimal porcentajeIGV, CancellationToken ct = default);
    Task<decimal> ObtenerTotalImpuestoPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default);
    Task<IReadOnlyList<(int Anio, int Mes)>> ListarMesesConMovimientoAsync(int empresaId, CancellationToken ct = default);
}
