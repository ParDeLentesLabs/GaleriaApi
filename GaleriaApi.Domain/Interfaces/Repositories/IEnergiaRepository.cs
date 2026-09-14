namespace GaleriaApi.Domain.Interfaces.Repositories;

using GaleriaApi.Domain.Entities;

/// <summary>Lecturas de los medidores de energía del padrón y la configuración del cálculo.</summary>
public interface IEnergiaRepository
{
    /// <summary>Factor y redondeo guardados; si no hay, los valores por defecto.</summary>
    Task<EnergiaConfiguracion> ObtenerConfiguracionAsync(int empresaId, CancellationToken ct = default);

    /// <summary>Guarda factor y redondeo y recalcula con ellos el consumo guardado en el padrón.</summary>
    Task GuardarConfiguracionAsync(int empresaId, decimal factor, bool redondear, CancellationToken ct = default);

    /// <summary>
    /// Tiendas activas del padrón (situación ACTUAL) con sus lecturas y la deuda de energía del período.
    /// Con <paramref name="padronId"/>, solo esa.
    /// </summary>
    Task<IReadOnlyList<EnergiaFila>> ObtenerFilasAsync(
        int empresaId, int mes, int anno, int? padronId = null, CancellationToken ct = default);

    /// <summary>
    /// Escribe una lectura (anterior, actual o manual) y recalcula el consumo guardado. Devuelve false
    /// si la tienda no está en el padrón activo.
    /// </summary>
    Task<bool> GuardarLecturaAsync(
        int empresaId, int padronId, string campo, decimal? valor, decimal factor, bool redondear,
        CancellationToken ct = default);

    /// <summary>Escribe varias lecturas manuales. Devuelve cuántas tiendas se encontraron.</summary>
    Task<int> GuardarLecturasManualesAsync(
        int empresaId, IReadOnlyList<(int PadronId, decimal? Valor)> lineas, CancellationToken ct = default);

    /// <summary>Paso 2: L. Actual → L. Anterior en las tiendas que tienen L. Actual.</summary>
    Task<EnergiaConversionResultado> ConvertirActualEnAnteriorAsync(int empresaId, CancellationToken ct = default);

    /// <summary>
    /// Paso 3: Lect. Manual → L. Actual en las tiendas con lectura manual y la L. Actual ya convertida.
    /// Anota las lecturas en el historial del período.
    /// </summary>
    Task<EnergiaConversionResultado> ConvertirManualEnActualAsync(
        int empresaId, int mes, int anno, decimal factor, bool redondear, CancellationToken ct = default);
}
