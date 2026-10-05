using System.ComponentModel.DataAnnotations;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Application.Dtos;

/// <summary>Cuerpo de <c>POST api/padron/{id}/anular</c>: el motivo queda registrado con quién y cuándo.</summary>
public sealed class AnularContratoDto
{
    [Required]
    [MaxLength(ReglasAnulacionContrato.MotivoMaximo)]
    public string Motivo { get; set; } = string.Empty;
}

/// <summary>Una cuota pendiente que se quitaría, para mostrarla antes de anular.</summary>
public sealed class CuotaAnulacionDto
{
    public string Grupo { get; init; } = string.Empty;

    /// <summary>«03/2026»: el mes y el año de la cuota.</summary>
    public string Periodo { get; init; } = string.Empty;

    public decimal Importe { get; init; }
    public string Moneda { get; init; } = string.Empty;
}

/// <summary>
/// Qué pasaría al anular un contrato (N-01): si se puede, por qué no, qué se quita y qué queda de la tienda. La pantalla lo
/// muestra tal cual antes de pedir el motivo.
/// </summary>
public sealed class AnulacionContratoDto
{
    public int PadronId { get; init; }
    public int? Reg { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public string Inquilino { get; init; } = string.Empty;
    public string Situacion { get; init; } = string.Empty;
    public DateTime? FechaInicio { get; init; }
    public DateTime? FechaFin { get; init; }
    public decimal PagoMensual { get; init; }
    public string Moneda { get; init; } = string.Empty;

    public bool PuedeAnular { get; init; }

    /// <summary>Por qué no se puede, en palabras para quien opera y con lo que hay que hacer antes.</summary>
    public IReadOnlyList<string> Impedimentos { get; init; } = [];

    /// <summary>Qué va a pasar al anular: lo que se quita, qué queda de la tienda y qué queda registrado.</summary>
    public IReadOnlyList<string> Efectos { get; init; } = [];

    public int CuotasTotal { get; init; }
    public int CargosCuentaCorriente { get; init; }
    public decimal TotalSoles { get; init; }
    public decimal TotalDolares { get; init; }

    /// <summary>Las primeras cuotas que se quitan (hasta 36), por mes.</summary>
    public IReadOnlyList<CuotaAnulacionDto> Cuotas { get; init; } = [];

    public int RecibosVigentes { get; init; }

    private const int CuotasQueSeMuestran = 36;

    public static AnulacionContratoDto Desde(ResumenAnulacionContrato r, EvaluacionAnulacion e) => new()
    {
        PadronId = r.PadronId,
        Reg = r.Reg,
        Tienda = r.Tienda,
        Inquilino = r.Inquilino,
        Situacion = r.Situacion,
        FechaInicio = r.FechaInicio,
        FechaFin = r.FechaFin,
        PagoMensual = r.PagoMensual,
        Moneda = r.Moneda,
        PuedeAnular = e.PuedeAnular,
        Impedimentos = e.Impedimentos,
        Efectos = e.Efectos,
        CuotasTotal = r.Cuotas.Count,
        CargosCuentaCorriente = r.CargosCuentaCorriente.Count,
        TotalSoles = r.Cuotas.Where(c => !Monedas.EsDolares(c.Moneda)).Sum(c => c.Importe),
        TotalDolares = r.Cuotas.Where(c => Monedas.EsDolares(c.Moneda)).Sum(c => c.Importe),
        RecibosVigentes = r.RecibosVigentes,
        Cuotas = r.Cuotas.Take(CuotasQueSeMuestran).Select(c => new CuotaAnulacionDto
        {
            Grupo = c.Grupo,
            Periodo = c.Mes is { } mes && c.Anno is { } anno ? $"{mes:00}/{anno}" : "—",
            Importe = c.Importe,
            Moneda = c.Moneda,
        }).ToList(),
    };
}
