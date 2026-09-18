using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface IDeudaRepository
{
    /// <summary>
    /// Genera las cuotas del lote. Devuelve cuantas se insertaron, cuantas se omitieron
    /// por existir ya una cuota de ese mes para el mismo contrato y cuantas se descartaron
    /// por caer fuera del periodo del contrato (el del Reg de la linea).
    /// </summary>
    /// <exception cref="ArgumentException">Si alguna linea no tiene un contrato activo: no se graba nada.</exception>
    Task<(int Insertadas, int Omitidas, int FueraDeContrato)> GenerarLoteAsync(
        int empresaId, IReadOnlyList<DeudaLinea> lineas, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CtaCteFila>> BuscarCtaCteRangoAsync(int empresaId, string reciboDesde, string reciboHasta, CancellationToken cancellationToken = default);
    /// <summary>
    /// Borra los cargos y, en la misma transacción, la cuota que Cobranza cobraría por cada uno
    /// y el saldo que sumó su generación.
    /// </summary>
    /// <exception cref="InvalidOperationException">Si algún cargo ya tiene cobros o descuento.</exception>
    Task<EliminacionCtaCte> EliminarCtaCteAsync(int empresaId, IReadOnlyList<int> ids, CancellationToken cancellationToken = default);

    /// <summary>Cuotas de alquiler del contrato (tienda + Reg), con lo cobrado y descontado de cada una.</summary>
    Task<IReadOnlyList<CuotaAlquiler>> ListarCuotasAlquilerAsync(int empresaId, string tienda, int reg, CancellationToken cancellationToken = default);

    /// <summary>Corrige importe, moneda y vencimiento de cuotas de alquiler pendientes.</summary>
    /// <exception cref="InvalidOperationException">Si alguna ya tiene cobros o descuento, o no existe.</exception>
    Task<int> ModificarCuotasAlquilerAsync(int empresaId, IReadOnlyList<CuotaAlquilerCambio> cambios, CancellationToken cancellationToken = default);

    /// <summary>
    /// Borra cuotas de alquiler pendientes (baja anticipada, mes de gracia) y vuelve a calcular
    /// si el contrato queda con alquiler pendiente.
    /// </summary>
    /// <exception cref="InvalidOperationException">Si alguna ya tiene cobros o descuento, o no existe.</exception>
    Task<int> EliminarCuotasAlquilerAsync(int empresaId, IReadOnlyList<int> ids, CancellationToken cancellationToken = default);
}
