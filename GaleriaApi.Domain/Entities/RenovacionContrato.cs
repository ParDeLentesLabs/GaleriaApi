namespace GaleriaApi.Domain.Entities;

/// <summary>
/// Datos del contrato que deja una renovacion. Se usan para generar las cuotas
/// del periodo nuevo: sin ellas el inquilino renovaba pero no le aparecia la deuda.
/// </summary>
public sealed record RenovacionContrato(
    int PadronId,
    string Puesto,
    int? Reg,
    string? Piso,
    decimal PagoMensual,
    string Moneda,
    DateTime FechaInicio,
    DateTime FechaFin,
    int NumeroMeses);

/// <summary>
/// Lo que se acuerda al renovar. Lo que no se indique se toma del contrato anterior, como FoxPro:
/// mismo plazo y mismo pago, empezando el día en que termina el anterior.
/// </summary>
public sealed record RenovacionSolicitud(
    int? NumeroMeses,
    decimal? PagoMensual,
    string? Moneda,
    DateTime? FechaInicio,
    string? Usuario);

/// <summary>El contrato nuevo y el que se renovó.</summary>
public sealed record RenovacionRealizada(
    RenovacionContrato Nuevo,
    int PadronAnteriorId,
    int? RegAnterior);
