namespace GaleriaApi.Application.Dtos;

public sealed class ConstanteImpuestoDto
{
    public int ConstanteImpuestoId { get; init; }
    public decimal PorcentajeRenta { get; init; }
    public decimal PorcentajeIGV { get; init; }
    public decimal UIT { get; init; }
    public decimal TasaRetencion { get; init; }
    public string Observacion { get; init; } = string.Empty;
    public DateTime FechaModificacion { get; init; }
}

public sealed class ActualizarConstanteImpuestoDto
{
    public decimal PorcentajeRenta { get; init; }
    public decimal PorcentajeIGV { get; init; }
    public decimal UIT { get; init; }
    public decimal TasaRetencion { get; init; }
    public string Observacion { get; init; } = string.Empty;
}

public sealed class PeriodoImpuestoDto
{
    public int PeriodoId { get; init; }
    public int Anio { get; init; }
    public int Mes { get; init; }
    public string Descripcion { get; init; } = string.Empty;
    public string Estado { get; init; } = string.Empty;
    public DateTime FechaCreacion { get; init; }
    public DateTime? FechaCierre { get; init; }
    public string NombreMes { get; init; } = string.Empty;
}

public sealed class CrearPeriodoDto
{
    public int Anio { get; init; }
    public int Mes { get; init; }
    public string Descripcion { get; init; } = string.Empty;
}

public sealed class ArrendamientoDto
{
    public int ArrendamientoId { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public string Piso { get; init; } = string.Empty;
    public decimal MontoBruto { get; init; }
    public decimal IGV { get; init; }
    public decimal MontoNeto { get; init; }
    public decimal ImpuestoRenta { get; init; }
    public string Estado { get; init; } = string.Empty;
    public DateTime FechaCalculo { get; init; }
}

public sealed class ResumenImpuestoPeriodoDto
{
    public PeriodoImpuestoDto Periodo { get; init; } = null!;
    public IReadOnlyList<ArrendamientoDto> Detalle { get; init; } = [];
    public decimal TotalMontoBruto { get; init; }
    public decimal TotalIGV { get; init; }
    public decimal TotalMontoNeto { get; init; }
    public decimal TotalImpuestoRenta { get; init; }
    public int CantidadTiendas { get; init; }
}

public sealed class CargarHistoricosResultadoDto
{
    public int PeriodosCreados { get; init; }
    public int PeriodosOmitidos { get; init; }
    public int PeriodosCalculados { get; init; }
    public IReadOnlyList<string> Detalle { get; init; } = [];
}
