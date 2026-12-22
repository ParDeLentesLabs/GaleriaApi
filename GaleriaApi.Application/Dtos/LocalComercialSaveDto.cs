using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos;

public sealed class LocalComercialSaveDto
{
    [Required]
    [MaxLength(20)]
    public string Codigo { get; init; } = string.Empty;

    public int? Reg { get; init; }
    public int? PisoId { get; init; }

    [MaxLength(50)]
    public string? PisoTexto { get; init; }

    [MaxLength(200)]
    public string? Nombre { get; init; }

    [MaxLength(20)]
    public string? Ruc { get; init; }

    [MaxLength(20)]
    public string? Dni { get; init; }

    [MaxLength(200)]
    public string? RepresentanteLegal { get; init; }

    [MaxLength(50)]
    public string? Telefono { get; init; }

    [MaxLength(50)]
    public string? Celular { get; init; }

    [MaxLength(500)]
    public string? Direccion { get; init; }

    public decimal? Metraje { get; init; }
    public DateTime? FechaInicio { get; init; }
    public DateTime? FechaFin { get; init; }
    public decimal? PagoMensual { get; init; }

    [MaxLength(10)]
    public string? Moneda { get; init; }

    [MaxLength(20)]
    public string? Situacion { get; init; }

    [MaxLength(5)]
    public string? Activo { get; init; }

    [MaxLength(5)]
    public string? TiendaLibre { get; init; }

    [MaxLength(20)]
    public string? Upe { get; init; }

    [MaxLength(30)]
    public string? PartidaElectronica { get; init; }

    [MaxLength(10)]
    public string? CancelaAl { get; init; }

    [MaxLength(10)]
    public string? CancelaMa { get; init; }

    public int? Orden { get; init; }

    [MaxLength(20)]
    public string? OrdenP { get; init; }

    /// <summary>La versión que trajo la ficha al abrirla (S-32). Sin ella se guarda como antes.</summary>
    public long? Version { get; init; }
}
