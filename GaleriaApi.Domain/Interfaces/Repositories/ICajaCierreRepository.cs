using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

/// <summary>Cierres de caja por día y los cambios hechos después en días cerrados.</summary>
public interface ICajaCierreRepository
{
    Task<CajaCierre?> ObtenerAsync(int empresaId, DateTime fecha, CancellationToken ct = default);

    Task<IReadOnlyList<CajaCierre>> ListarAsync(int empresaId, DateTime desde, DateTime hasta, CancellationToken ct = default);

    /// <summary>Guarda el cierre; false si ese día ya estaba cerrado (no se pisa el primero).</summary>
    Task<bool> GuardarAsync(CajaCierre cierre, CancellationToken ct = default);

    Task RegistrarReaperturaAsync(CajaReapertura reapertura, CancellationToken ct = default);

    Task<IReadOnlyList<CajaReapertura>> ListarReaperturasAsync(int empresaId, DateTime desde, DateTime hasta, CancellationToken ct = default);

    /// <summary>Fecha del recibo o egreso con ese número (null si no existe).</summary>
    Task<DateTime?> FechaDeReciboAsync(int empresaId, string recibo, CancellationToken ct = default);

    /// <summary>Días antes de <paramref name="antesDe"/> (desde <paramref name="desde"/>) con recibos o egresos y sin cierre.</summary>
    Task<IReadOnlyList<DateTime>> DiasSinCerrarAsync(int empresaId, DateTime desde, DateTime antesDe, CancellationToken ct = default);

    /// <summary>Galerías activas (para el cierre automático).</summary>
    Task<IReadOnlyList<int>> GaleriasActivasAsync(CancellationToken ct = default);
}
