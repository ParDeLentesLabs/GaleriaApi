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

/// <summary>
/// El contrato nuevo y el que se renovó. Si el nuevo empieza después de hoy queda FUTURO y el anterior sigue
/// ACTUAL hasta esa fecha (<paramref name="AnteriorCerrado"/> = false).
/// </summary>
public sealed record RenovacionRealizada(
    RenovacionContrato Nuevo,
    int PadronAnteriorId,
    int? RegAnterior,
    string SituacionNueva = "ACTUAL",
    bool AnteriorCerrado = true);

/// <summary>Resultado del alta de un contrato: su situación y, si la tienda ya tenía uno, cuál.</summary>
public sealed record AltaContrato(
    int PadronId,
    string Situacion,
    int? PadronAnteriorId = null,
    int? RegAnterior = null,
    DateTime? FinAnterior = null,
    bool AnteriorCerrado = false,
    DateTime? FechaInicio = null);

/// <summary>
/// El contrato vigente (o a futuro) de una tienda que termina último: el contrato siguiente tiene que empezar
/// cuando este termine. <paramref name="InicioSiguiente"/> es su primer día libre (el mes siguiente a su última cuota).
/// </summary>
public sealed record ContratoVigenteDeTienda(
    int PadronId,
    int? Reg,
    string Nombre,
    string Situacion,
    DateTime? FechaInicio,
    DateTime? FechaFin,
    DateTime? InicioSiguiente = null);

/// <summary>Lo que se acuerda al ampliar el plazo de un contrato con una adenda.</summary>
public sealed record AmpliacionSolicitud(
    int MesesAgregados,
    decimal? PagoMensual,
    string? Observacion,
    string? Usuario);

/// <summary>
/// La ampliación hecha. <paramref name="Periodo"/> describe solo los meses agregados (empieza el mes siguiente a la última cuota),
/// para generar sus cuotas con la misma regla que el alta y la renovación.
/// </summary>
public sealed record AmpliacionRealizada(
    int AmpliacionId,
    int Numero,
    RenovacionContrato Periodo,
    DateTime FinAnterior,
    DateTime FinNuevo,
    int MesesTotal);

/// <summary>Una ampliación registrada (adenda), para el historial y para imprimirla.</summary>
public sealed record AmpliacionContrato(
    int AmpliacionId,
    int PadronId,
    int? Reg,
    string Tienda,
    int Numero,
    DateTime FechaFinAnterior,
    DateTime FechaFinNueva,
    int MesesAnteriores,
    int MesesAgregados,
    decimal PagoMensual,
    string? Moneda,
    string? Observacion,
    string? Usuario,
    DateTime FechaRegistroUtc);
