using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface IRecibosMantenimientoRepository
{
    /// <summary>
    /// Cuadro del mes: los contratos activos con cargo de mantenimiento en el mes o con deuda
    /// anterior, cada uno con sus cargos por concepto, lo cobrado y lo que falta.
    /// </summary>
    Task<CuadroMantenimientoResultado> ObtenerCuadroAsync(int empresaId, int mes, int anno, CancellationToken cancellationToken = default);
}
