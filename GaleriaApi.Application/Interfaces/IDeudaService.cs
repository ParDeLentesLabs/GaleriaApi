using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IDeudaService
{
    /// <summary>Genera las cuotas de alquiler. Devuelve insertadas y omitidas por duplicado.</summary>
    Task<(int Insertadas, int Omitidas, int FueraDeContrato)> GenerarDeudasAlquilerAsync(int usuarioId, int empresaId, GenerarDeudasDto dto, CancellationToken cancellationToken = default);
    /// <summary>
    /// Genera el cargo del concepto a las tiendas del rango, cobrable con el mantenimiento.
    /// Devuelve lo generado con su recibo y lo omitido por existir ya el cargo del mes.
    /// </summary>
    Task<DeudasVariasResultadoDto> GenerarDeudasVariasAsync(int usuarioId, int empresaId, GenerarDeudasVariasDto dto, CancellationToken cancellationToken = default);

    /// <summary>Conceptos de cobro con el motivo por el que no se generan aquí, si no se admiten.</summary>
    Task<IReadOnlyList<ConceptoDeudaVariaDto>> ListarConceptosDeudasVariasAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default);

    /// <summary>Tiendas del rango que recibirían el cargo, y las que ya lo tienen en el mes.</summary>
    Task<IReadOnlyList<TiendaDeudaVariaDto>> VistaPreviaDeudasVariasAsync(
        int usuarioId, int empresaId, string cconcepto, string tiendaDe, string tiendaA, int mes, int anno,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CtaCteFilaDto>> BuscarCtaCteRangoAsync(int empresaId, string reciboDesde, string reciboHasta, CancellationToken cancellationToken = default);
    Task<EliminarCtaCteResultadoDto> EliminarCtaCteAsync(int empresaId, IReadOnlyList<int> ids, CancellationToken cancellationToken = default);

    /// <summary>Cuotas de alquiler del contrato (tienda + Reg) con su estado de cobro.</summary>
    Task<IReadOnlyList<CuotaAlquilerDto>> ListarCuotasAlquilerAsync(int usuarioId, int empresaId, string tienda, int reg, CancellationToken cancellationToken = default);

    /// <summary>Corrige importe, moneda y vencimiento de cuotas pendientes. Devuelve cuántas cambiaron.</summary>
    Task<int> ModificarCuotasAlquilerAsync(int usuarioId, int empresaId, ModificarCuotasAlquilerDto dto, CancellationToken cancellationToken = default);

    /// <summary>Borra cuotas pendientes (baja anticipada, mes de gracia). Devuelve cuántas se borraron.</summary>
    Task<int> EliminarCuotasAlquilerAsync(int usuarioId, int empresaId, IReadOnlyList<int> ids, CancellationToken cancellationToken = default);
}
