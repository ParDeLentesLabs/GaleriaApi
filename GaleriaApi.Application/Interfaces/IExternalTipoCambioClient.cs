namespace GaleriaApi.Application.Interfaces;

/// <summary>Abstrae el acceso a la API externa de tipo de cambio (peruapi.com).</summary>
public interface IExternalTipoCambioClient
{
    /// <summary>
    /// Obtiene el tipo de cambio USD/PEN de SUNAT para la fecha indicada.
    /// Devuelve null si la API no responde o la fecha no tiene datos.
    /// </summary>
    Task<ExternalTcResult?> ObtenerAsync(DateOnly fecha, CancellationToken ct = default);
}

public sealed record ExternalTcResult(decimal Compra, decimal Venta, string Moneda, string Fuente);
