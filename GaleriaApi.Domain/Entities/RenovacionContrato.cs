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
