namespace GaleriaApi.Application.Interfaces;

/// <summary>Consultas propias del tablero de inicio (lo demás sale de Caja, Deudores y Vencimientos).</summary>
public interface IInicioRepository
{
    Task<OcupacionInicio> ObtenerOcupacionAsync(int empresaId, DateTime hoy, CancellationToken ct = default);

    /// <summary>Cómo va el mes: cuotas de alquiler, energía, mantenimiento, TC del día e impuesto del mes anterior.</summary>
    Task<AvanceMesInicio> ObtenerAvanceMesAsync(int empresaId, int anio, int mes, DateTime hoy, CancellationToken ct = default);
}

public sealed record OcupacionInicio(int Tiendas, int Ocupadas, int VencidosSinRenovar);

public sealed record AvanceMesInicio
{
    public int ContratosVigentes { get; init; }
    public int ConCuotaAlquiler { get; init; }
    public int TiendasEnergia { get; init; }
    public int TiendasMantenimiento { get; init; }
    public DateTime? TipoCambioFecha { get; init; }
    public decimal? TipoCambioCompra { get; init; }
    public decimal? TipoCambioVenta { get; init; }
    public bool ImpuestoPeriodoExiste { get; init; }
    public string ImpuestoEstado { get; init; } = string.Empty;
    public int ImpuestoFilas { get; init; }
    public int ImpuestoPagadas { get; init; }
    public DateTime? ImpuestoVencimiento { get; init; }
}

public interface IInicioService
{
    Task<GaleriaApi.Application.Dtos.InicioResumenDto> ObtenerResumenAsync(
        int empresaId, IReadOnlySet<int> modulos, bool superAdmin, CancellationToken ct = default);
}
