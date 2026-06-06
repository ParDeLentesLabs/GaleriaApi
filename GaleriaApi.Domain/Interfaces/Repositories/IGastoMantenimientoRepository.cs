namespace GaleriaApi.Domain.Interfaces.Repositories;

using GaleriaApi.Domain.Entities;

public interface IGastoMantenimientoRepository
{
    Task<IReadOnlyList<GastoMantenimientoItem>> ObtenerPadronAsync(int empresaId, CancellationToken ct = default);

    Task<IReadOnlyList<ConceptoMantenimiento>> ObtenerConceptosAsync(int empresaId, CancellationToken ct = default);

    Task<int> ObtenerProximoReciboAsync(int empresaId, CancellationToken ct = default);

    /// <summary>Devuelve monto por puesto del mes anterior para el concepto dado.</summary>
    Task<IReadOnlyDictionary<string, decimal>> ObtenerMontosMesAnteriorAsync(
        int empresaId, int mes, int anno, string cconcepto, CancellationToken ct = default);

    /// <summary>
    /// Inserta en CtaCte un registro por cada línea recibida, omitiendo duplicados
    /// (mismo Puesto + Mes + Anno + CConcepto con Concepto != 'ANULADO').
    /// Devuelve la cantidad de filas insertadas.
    /// </summary>
    Task<int> GenerarDeudaAsync(int empresaId, GenerarGastoMantenimientoRequest request, CancellationToken ct = default);
}
