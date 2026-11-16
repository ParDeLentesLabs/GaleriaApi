using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface IDescuentoRepository
{
    Task<IReadOnlyList<Descuento>> ListarPorEmpresaAsync(int empresaId, CancellationToken ct = default);

    /// <summary>Contratos que empiezan después del día 1 del mes, con sus cuotas de mantenimiento.</summary>
    Task<IReadOnlyList<DescuentoProRataFila>> CalcularProRataAsync(int empresaId, int mes, int anno, CancellationToken ct = default);

    /// <summary>
    /// Rebaja la cuota de mantenimiento de cada contrato y registra el descuento. Todo o nada:
    /// si un contrato no se puede descontar no se aplica ninguno.
    /// </summary>
    /// <exception cref="InvalidOperationException">Si algún contrato no admite el descuento.</exception>
    Task<IReadOnlyList<DescuentoAplicacion>> AplicarAsync(
        int empresaId, int mes, int anno, IReadOnlyList<DescuentoSolicitud> solicitudes, string usuario,
        CancellationToken ct = default);

    /// <summary>Devuelve a las cuotas lo descontado y deja el descuento sin efecto.</summary>
    /// <exception cref="InvalidOperationException">Si no está aplicado o la cuota ya se cobró con el descuento.</exception>
    Task<DescuentoQuitado?> QuitarAsync(int empresaId, int descuentoId, string usuario, CancellationToken ct = default);
}
