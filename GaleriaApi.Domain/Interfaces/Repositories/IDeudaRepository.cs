using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface IDeudaRepository
{
    /// <summary>
    /// Genera las cuotas del lote. Devuelve cuantas se insertaron, cuantas se omitieron
    /// por existir ya una cuota de ese mes para la misma tienda y cuantas se descartaron
    /// por caer fuera del periodo del contrato vigente.
    /// </summary>
    Task<(int Insertadas, int Omitidas, int FueraDeContrato)> GenerarLoteAsync(
        int empresaId, IReadOnlyList<DeudaLinea> lineas, CancellationToken cancellationToken = default);
    Task<int> GenerarCtaCteAsync(int empresaId, IReadOnlyList<CtaCteLinea> lineas, CancellationToken cancellationToken = default);
    Task<int> ObtenerProximoReciboCtaCteAsync(int empresaId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CtaCteFila>> BuscarCtaCteRangoAsync(int empresaId, string reciboDesde, string reciboHasta, CancellationToken cancellationToken = default);
    /// <summary>
    /// Borra los cargos y, en la misma transacción, la cuota que Cobranza cobraría por cada uno
    /// y el saldo que sumó su generación.
    /// </summary>
    /// <exception cref="InvalidOperationException">Si algún cargo ya tiene cobros o descuento.</exception>
    Task<EliminacionCtaCte> EliminarCtaCteAsync(int empresaId, IReadOnlyList<int> ids, CancellationToken cancellationToken = default);
}
