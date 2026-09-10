namespace GaleriaApi.Domain.Interfaces.Repositories;

using GaleriaApi.Domain.Entities;

public interface IGastoMantenimientoRepository
{
    /// <summary>
    /// Padron activo con el nombre del cliente. Con mes/anno/cconcepto adjunta ademas el
    /// estado del cargo de ese mes (generado, importe, recibo y cuanto se cobro).
    /// </summary>
    Task<IReadOnlyList<GastoMantenimientoItem>> ObtenerPadronAsync(
        int empresaId, int? mes, int? anno, string? cconcepto, CancellationToken ct = default);

    Task<IReadOnlyList<ConceptoMantenimiento>> ObtenerConceptosAsync(int empresaId, CancellationToken ct = default);

    Task<int> ObtenerProximoReciboAsync(int empresaId, CancellationToken ct = default);

    /// <summary>Devuelve monto por puesto del mes anterior para el concepto dado.</summary>
    Task<IReadOnlyDictionary<string, decimal>> ObtenerMontosMesAnteriorAsync(
        int empresaId, int mes, int anno, string cconcepto, CancellationToken ct = default);

    /// <summary>
    /// Inserta en CtaCte un registro por cada línea recibida, omitiendo duplicados
    /// (mismo Puesto + Mes + Anno + CConcepto con Concepto != 'ANULADO').
    /// Devuelve el detalle linea a linea: lo generado con su recibo y lo omitido.
    /// </summary>
    Task<GenerarGastoMantenimientoResultado> GenerarDeudaAsync(int empresaId, GenerarGastoMantenimientoRequest request, CancellationToken ct = default);

    /// <summary>Padrón activo con campos de lectura de luz eléctrica.</summary>
    Task<IReadOnlyList<PadronLuzItem>> ObtenerPadronConLecturasAsync(int empresaId, CancellationToken ct = default);

    /// <summary>Actualiza LecturaActual en Padron, recalcula Consumo/Luz, y replica en PadronLectura.</summary>
    Task<int> ActualizarLecturasAsync(int empresaId, decimal factor, int anno, int mes, IEnumerable<(string Puesto, decimal LecturaActual)> lineas, CancellationToken ct = default);

    /// <summary>Padrón activo con campos de lectura de agua.</summary>
    Task<IReadOnlyList<PadronAguaItem>> ObtenerPadronConLecturasAguaAsync(int empresaId, CancellationToken ct = default);

    /// <summary>Actualiza LecturaAguaActual en Padron, recalcula ConsumoAgua/Agua, y replica en PadronLectura.</summary>
    Task<int> ActualizarLecturasAguaAsync(int empresaId, decimal factor, int anno, int mes, IEnumerable<(string Puesto, decimal LecturaActual)> lineas, CancellationToken ct = default);
}
