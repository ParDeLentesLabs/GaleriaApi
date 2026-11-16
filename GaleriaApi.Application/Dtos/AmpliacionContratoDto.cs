using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos;

/// <summary>Ampliar el plazo del mismo contrato con una adenda: cuántos meses y, si cambia, el pago mensual.</summary>
public sealed class AmpliarContratoDto
{
    [Range(1, 120, ErrorMessage = "Indique cuántos meses se amplía el contrato: entre 1 y 120.")]
    public int MesesAgregados { get; init; }

    [Range(typeof(decimal), "0.01", "999999.99", ErrorMessage = "El pago mensual tiene que ser mayor que cero.")]
    public decimal? PagoMensual { get; init; }

    [MaxLength(400)]
    public string? Observacion { get; init; }
}

/// <summary>La ampliación hecha, con las cuotas de los meses agregados y el número de la adenda para imprimirla.</summary>
public sealed class AmpliacionResultadoDto
{
    public int AmpliacionId { get; init; }
    public int Numero { get; init; }
    public int PadronId { get; init; }
    public int? Reg { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public DateTime FechaFinAnterior { get; init; }
    public DateTime FechaFinNueva { get; init; }
    public int MesesAgregados { get; init; }
    public int NumeroMesesTotal { get; init; }
    public decimal PagoMensual { get; init; }
    public string Moneda { get; init; } = "SOLES";
    public int CuotasGeneradas { get; init; }
    public decimal TotalGenerado { get; init; }

    /// <summary>Meses agregados que ya tenían su cuota en este contrato: no se duplican.</summary>
    public int CuotasOmitidas { get; init; }

    /// <summary>Se rellena solo si la ampliación quedó pero las cuotas no.</summary>
    public string? Aviso { get; init; }
}

/// <summary>Una adenda registrada, para el historial del contrato y para volver a imprimirla.</summary>
public sealed class AmpliacionDto
{
    public int AmpliacionId { get; init; }
    public int Numero { get; init; }
    public int PadronId { get; init; }
    public int? Reg { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public DateTime FechaFinAnterior { get; init; }
    public DateTime FechaFinNueva { get; init; }
    public int MesesAnteriores { get; init; }
    public int MesesAgregados { get; init; }
    public decimal PagoMensual { get; init; }
    public string? Moneda { get; init; }
    public string? Observacion { get; init; }
    public string? Usuario { get; init; }
    public DateTime FechaRegistro { get; init; }
}

/// <summary>El contrato que un contrato nuevo de la tienda tiene que seguir: empieza el día de su <see cref="FechaFin"/>.</summary>
public sealed class ContratoVigenteDeTiendaDto
{
    public int PadronId { get; init; }
    public int? Reg { get; init; }
    public string Nombre { get; init; } = string.Empty;
    public string Situacion { get; init; } = "ACTUAL";
    public DateTime? FechaInicio { get; init; }
    public DateTime? FechaFin { get; init; }

    /// <summary>
    /// Primer día en que puede empezar el contrato siguiente: el mes siguiente a la última cuota (con fin «último día»,
    /// 31/12, es el 01/01). La pantalla lo propone como inicio.
    /// </summary>
    public DateTime? InicioSiguiente { get; init; }
}

/// <summary>Resultado del alta: si la tienda ya tenía contrato, el nuevo es el siguiente (FUTURO o ACTUAL).</summary>
public sealed class AltaContratoDto
{
    public int Id { get; init; }
    public string Situacion { get; init; } = "ACTUAL";
    public int? PadronAnteriorId { get; init; }
    public int? RegAnterior { get; init; }
    public DateTime? FinAnterior { get; init; }
    public bool AnteriorCerrado { get; init; }
    public DateTime? FechaInicio { get; init; }
}
