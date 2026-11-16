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
    Task<PeriodoImpuesto?> ObtenerPeriodoPorIdAsync(int periodoId, int empresaId, CancellationToken ct = default);
    Task<int> InsertarPeriodoAsync(PeriodoImpuesto periodo, CancellationToken ct = default);
    Task<int> ActualizarPeriodoAsync(PeriodoImpuesto periodo, CancellationToken ct = default);

    /// <summary>Borra el período solo si no tiene filas declaradas. Devuelve las filas borradas.</summary>
    Task<int> EliminarPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default);
    Task<int> CerrarPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default);
    Task<int> ReabrirPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default);

    /// <summary>Compra SUNAT de la última fecha hasta <paramref name="hasta"/> (o la última que haya).</summary>
    Task<decimal?> ObtenerTipoCambioSunatAsync(DateTime hasta, CancellationToken ct = default);

    // Arrendamiento
    /// <summary>Contratos en situación ACTUAL, uno por tienda, en el orden físico de los pisos.</summary>
    /// <summary>
    /// Los contratos que se declaran. Con <paramref name="desde"/> y <paramref name="hasta"/> manda
    /// el que estuvo vigente en ese período (aunque hoy figure VENCIDO por una renovación); sin
    /// fechas, el ACTUAL de cada tienda.
    /// </summary>
    Task<IReadOnlyList<ContratoImpuesto>> ListarContratosVigentesAsync(
        int empresaId, DateTime? desde = null, DateTime? hasta = null, CancellationToken ct = default);
    Task<IReadOnlyList<Arrendamiento>> ListarArrendamientoAsync(int periodoId, int empresaId, CancellationToken ct = default);

    /// <summary>
    /// Graba la declaración del período (arren.scx «Grabar»): reemplaza las filas por las
    /// marcadas y guarda el TC y la fecha de emisión. Falla si ya hay pagos registrados.
    /// </summary>
    Task ReemplazarArrendamientoAsync(
        int periodoId, int empresaId, IReadOnlyList<Arrendamiento> filas, decimal tipoCambio, DateTime fechaEmision,
        CancellationToken ct = default);

    /// <summary>Datos de SUNAT (cuadro2.scx «Grabar»): actualiza las filas existentes e inserta las nuevas.</summary>
    Task GuardarFilasSunatAsync(int periodoId, int empresaId, IReadOnlyList<Arrendamiento> filas, CancellationToken ct = default);

    Task<int> EliminarFilaAsync(int periodoId, int arrendamientoId, int empresaId, CancellationToken ct = default);

    /// <summary>Filas declaradas de todos los períodos del año, con su mes (rimpuesto.FRX).</summary>
    Task<IReadOnlyList<(int Mes, Arrendamiento Fila)>> ListarArrendamientoAnualAsync(int empresaId, int anio, CancellationToken ct = default);
}
