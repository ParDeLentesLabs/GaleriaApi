using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IImpuestosService
{
    Task<ConstanteImpuestoDto> ObtenerConstantesAsync(int empresaId, CancellationToken ct = default);
    Task<ConstanteImpuestoDto> GuardarConstantesAsync(int empresaId, ActualizarConstanteImpuestoDto dto, CancellationToken ct = default);

    Task<IReadOnlyList<PeriodoImpuestoDto>> ListarPeriodosAsync(int empresaId, CancellationToken ct = default);
    Task<PeriodoImpuestoDto> CrearPeriodoAsync(int empresaId, CrearPeriodoDto dto, CancellationToken ct = default);

    /// <summary>Vencimiento y tipo de cambio del período (periodo.DBF de FoxPro).</summary>
    Task<PeriodoImpuestoDto> ActualizarPeriodoAsync(int periodoId, int empresaId, ActualizarPeriodoDto dto, CancellationToken ct = default);

    /// <summary>Borra un período creado por error; solo si todavía no tiene filas grabadas.</summary>
    Task EliminarPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default);
    Task<PeriodoImpuestoDto> CerrarPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default);

    /// <summary>Reabre un periodo cerrado para poder recalcularlo.</summary>
    Task<PeriodoImpuestoDto> ReabrirPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default);

    /// <summary>Contratos vigentes con el impuesto calculado, antes de grabar (arren.scx).</summary>
    Task<PropuestaImpuestoDto> ObtenerPropuestaAsync(int periodoId, int empresaId, decimal? tipoCambio, CancellationToken ct = default);

    /// <summary>Graba los contratos marcados como la declaración del período.</summary>
    Task<ResumenImpuestoPeriodoDto> GrabarAsync(int periodoId, int empresaId, GrabarImpuestoDto dto, CancellationToken ct = default);

    Task<ResumenImpuestoPeriodoDto> ObtenerResumenPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default);

    /// <summary>Datos de SUNAT (cuadro2.scx): corrige filas, registra el pago o agrega líneas.</summary>
    Task<ResumenImpuestoPeriodoDto> GuardarSunatAsync(int periodoId, int empresaId, GuardarSunatDto dto, CancellationToken ct = default);
    Task<ResumenImpuestoPeriodoDto> EliminarFilaAsync(int periodoId, int arrendamientoId, int empresaId, CancellationToken ct = default);

    /// <summary>Reporte de Impuestos del año por tienda, con los pagos (rimpuesto.FRX).</summary>
    Task<ReporteAnualImpuestoDto> ReporteAnualAsync(int empresaId, int anio, CancellationToken ct = default);
}
