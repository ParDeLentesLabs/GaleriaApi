using GaleriaApi.Domain.Entities;
using GaleriaApi.Api.Authorization;
using System.Security.Claims;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/padron")]
[Authorize(Policy = "AccessToken")]
// El padron es el maestro de contratos: se consulta desde todas partes.
[LecturaLibre]
[Modulo(13)]
public sealed class PadronController : ControllerBase
{
    private const string MensajeAnular = "Anular un contrato lo hace la administración: el administrador de la galería o el SuperAdmin.";

    private readonly IPadronService _padronService;

    public PadronController(IPadronService padronService)
    {
        _padronService = padronService;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PadronDto>>> GetByEmpresa(CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var items = await _padronService.ListarPorEmpresaAsync(usuarioId, empresaId, cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpGet("paged")]
    public async Task<ActionResult<PadronPagedResponseDto>> GetPaged(
        [FromQuery] string? busqueda,
        [FromQuery] string? piso,
        [FromQuery] bool incluirInactivas = true,
        [FromQuery] string? situacion = null,
        [FromQuery] string? orderMode = "TIENDA",
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var response = await _padronService.ListarPaginadoPorEmpresaAsync(
                usuarioId,
                empresaId,
                busqueda,
                piso,
                incluirInactivas,
                situacion,
                orderMode,
                page,
                pageSize,
                cancellationToken);

            return Ok(response);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpGet("buscar-pendiente")]
    public async Task<ActionResult<PadronDto?>> GetPendiente([FromQuery] string puesto, [FromQuery] string dni, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        if (string.IsNullOrWhiteSpace(puesto) || string.IsNullOrWhiteSpace(dni))
        {
            return BadRequest(new { message = "Puesto y DNI son obligatorios." });
        }

        try
        {
            var item = await _padronService.ObtenerPendienteAsync(usuarioId, empresaId, puesto, dni, cancellationToken);
            return Ok(item);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>
    /// El contrato vigente (o a futuro) de la tienda que termina último: al registrar otro contrato en la misma tienda,
    /// el nuevo tiene que empezar el día en que este termina. <c>contrato</c> es null si la tienda está libre.
    /// </summary>
    [HttpGet("vigente-de-tienda")]
    public async Task<ActionResult> GetVigenteDeTienda([FromQuery] string? puesto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        if (string.IsNullOrWhiteSpace(puesto))
        {
            return BadRequest(new { message = "Indique la tienda." });
        }

        try
        {
            var contrato = await _padronService.ObtenerVigenteDeTiendaAsync(usuarioId, empresaId, puesto, cancellationToken);
            return Ok(new { contrato });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost]
    public async Task<ActionResult> Create([FromBody] PadronSaveDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        if (dto is null || string.IsNullOrWhiteSpace(dto.Puesto) || string.IsNullOrWhiteSpace(dto.Nombre))
        {
            return BadRequest(new { message = "Puesto y nombre son obligatorios." });
        }

        try
        {
            var alta = await _padronService.CrearAsync(usuarioId, empresaId, dto, cancellationToken);
            var anterior = alta.RegAnterior is { } reg ? $"el Reg {reg}" : "el contrato vigente";
            var empieza = alta.FechaInicio is { } inicio ? $"empieza el {inicio:dd/MM/yyyy}" : "empieza en su fecha de inicio";
            var message = alta.Situacion == ContratoSiguiente.Futuro
                ? alta.PadronAnteriorId is null
                    ? $"Contrato registrado a futuro: {empieza} y ese día pasa solo a ACTUAL."
                    : $"Contrato registrado a futuro: {empieza} y ese día pasa solo a ACTUAL; hasta entonces la tienda sigue con {anterior}."
                : alta.AnteriorCerrado
                    ? $"Contrato registrado: reemplaza a {anterior}, que quedó VENCIDO."
                    : "Contrato registrado.";

            return Ok(new
            {
                id = alta.Id,
                situacion = alta.Situacion,
                padronAnteriorId = alta.PadronAnteriorId,
                regAnterior = alta.RegAnterior,
                finAnterior = alta.FinAnterior,
                anteriorCerrado = alta.AnteriorCerrado,
                fechaInicio = alta.FechaInicio,
                message,
            });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ContratoEnConflictoException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("{padronId:int}")]
    public async Task<ActionResult> Update(int padronId, [FromBody] PadronSaveDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        if (dto is null || string.IsNullOrWhiteSpace(dto.Puesto) || string.IsNullOrWhiteSpace(dto.Nombre))
        {
            return BadRequest(new { message = "Puesto y nombre son obligatorios." });
        }

        try
        {
            var updated = await _padronService.ActualizarAsync(usuarioId, empresaId, padronId, dto, cancellationToken);
            if (!updated)
            {
                return NotFound(new { message = "Registro no encontrado." });
            }

            return Ok(new { success = true });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ContratoEnConflictoException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>
    /// Qué pasaría al anular el contrato: las cuotas y cargos pendientes que se quitan, los cobros que lo impiden y qué
    /// queda de la tienda. La pantalla lo muestra antes de pedir el motivo (N-01).
    /// </summary>
    [SoloAdministracion(MensajeAnular)]
    [HttpGet("{padronId:int}/anulacion")]
    public async Task<ActionResult> GetAnulacion(int padronId, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var resumen = await _padronService.ResumenAnulacionAsync(usuarioId, empresaId, padronId, cancellationToken);
            return resumen is null ? NotFound(new { message = "Registro no encontrado." }) : Ok(resumen);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>
    /// Anula el contrato con su motivo: quita sus cuotas y cargos pendientes en el mismo acto y lo deja registrado (quién,
    /// cuándo y por qué). Un contrato con cobros no se anula (409). Reemplaza al borrado directo, que dejaba las cuotas
    /// pendientes sin contrato (N-01).
    /// </summary>
    [SoloAdministracion(MensajeAnular)]
    [HttpPost("{padronId:int}/anular")]
    public async Task<ActionResult> Anular(int padronId, [FromBody] AnularContratoDto? dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        var usuario = User.FindFirst(ClaimTypes.Name)?.Value ?? User.FindFirst("username")?.Value;

        try
        {
            var hecho = await _padronService.AnularAsync(usuarioId, empresaId, padronId, dto?.Motivo ?? string.Empty, usuario, cancellationToken);
            if (hecho is null)
            {
                return NotFound(new { message = "Registro no encontrado." });
            }

            var quito = hecho.CuotasQuitadas > 0 || hecho.CargosQuitados > 0
                ? $" Se quitaron {hecho.CuotasQuitadas} cuota(s) pendiente(s)" + (hecho.CargosQuitados > 0 ? $" y {hecho.CargosQuitados} cargo(s) de la cuenta corriente." : ".")
                : " No tenía deuda pendiente.";
            return Ok(new { success = true, anulacion = hecho, message = $"Contrato anulado.{quito}" });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ContratoNoAnulableException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>
    /// El borrado directo ya no existe: dejaba las cuotas pendientes sin contrato. Un contrato se anula con su motivo
    /// (<c>POST api/padron/{id}/anular</c>) y antes se puede ver qué pasaría (<c>GET api/padron/{id}/anulacion</c>).
    /// </summary>
    [SoloAdministracion(MensajeAnular)]
    [HttpDelete("{padronId:int}")]
    public ActionResult Delete(int padronId) => StatusCode(StatusCodes.Status410Gone, new
    {
        message = "Un contrato ya no se elimina: se anula con su motivo (POST api/padron/{id}/anular), y antes se puede ver qué pasaría (GET api/padron/{id}/anulacion).",
    });

    /// <summary>
    /// Genera la deuda de alquiler del contrato. El alta no la genera sola: la pantalla
    /// de Asignaciones pregunta al terminar y llama aqui cuando el usuario dice que si.
    /// </summary>
    [HttpPost("{padronId:int}/generar-cuotas")]
    public async Task<ActionResult> GenerarCuotas(int padronId, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var resultado = await _padronService.GenerarCuotasAsync(usuarioId, empresaId, padronId, cancellationToken);
            if (resultado is null)
            {
                return NotFound(new { message = "Contrato no encontrado." });
            }

            return Ok(new { id = resultado.PadronId, resultado, message = resultado.Mensaje });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException ex)
        {
            // Contrato dado de baja: no se le generan cuotas.
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>
    /// Renueva el contrato (FoxPro RENOVAR): contrato nuevo con su Reg, que empieza donde termina el
    /// anterior (nunca antes), con el plazo y el pago que se envíen (por defecto los mismos), y sus cuotas.
    /// Si el nuevo ya empezó queda ACTUAL y el anterior VENCIDO; si empieza después de hoy queda FUTURO y el
    /// anterior sigue vigente hasta entonces. Se puede renovar desde Ver Padrón y desde Contratos.
    /// </summary>
    [Modulo(13, 5014)]
    [HttpPost("{padronId:int}/renovar")]
    public async Task<ActionResult> Renovar(int padronId, [FromBody] RenovarContratoDto? dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        var usuario = User.FindFirst(ClaimTypes.Name)?.Value ?? User.FindFirst("username")?.Value;

        try
        {
            var renovacion = await _padronService.RenovarAsync(usuarioId, empresaId, padronId, dto, usuario, cancellationToken);
            if (renovacion is null)
            {
                return NotFound(new { message = "Registro no encontrado." });
            }

            var aFuturo = renovacion.Situacion == ContratoSiguiente.Futuro
                ? $" Queda a futuro: empieza el {renovacion.FechaInicio:dd/MM/yyyy} y hasta entonces sigue vigente el contrato anterior."
                : string.Empty;
            var mensaje = renovacion.Aviso ?? (renovacion.CuotasGeneradas > 0
                ? $"Contrato renovado: el registro generado es {renovacion.Reg}, por {renovacion.NumeroMeses} mes(es). Se generaron {renovacion.CuotasGeneradas} cuota(s) por cobrar.{aFuturo}"
                : $"Contrato renovado: el registro generado es {renovacion.Reg}. No se generaron cuotas: revise el plazo y el pago mensual del contrato.{aFuturo}");

            return Ok(new { id = renovacion.PadronId, renovacion, message = mensaje });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    /// <summary>
    /// Amplía el plazo del mismo contrato con una adenda (no crea otro Reg): suma meses desde su fin, con el pago
    /// mensual acordado para ellos, y genera las cuotas de esos meses. Sirve aunque el contrato no haya terminado.
    /// La adenda se imprime desde api/padron/{id}/contrato/adenda/{ampliacionId}/word y /pdf.
    /// </summary>
    [Modulo(13, 5014)]
    [HttpPost("{padronId:int}/ampliar")]
    public async Task<ActionResult> Ampliar(int padronId, [FromBody] AmpliarContratoDto? dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        if (dto is null)
        {
            return BadRequest(new { message = "Indique cuántos meses se amplía el contrato." });
        }

        var usuario = User.FindFirst(ClaimTypes.Name)?.Value ?? User.FindFirst("username")?.Value;

        try
        {
            var ampliacion = await _padronService.AmpliarAsync(usuarioId, empresaId, padronId, dto, usuario, cancellationToken);
            if (ampliacion is null)
            {
                return NotFound(new { message = "Registro no encontrado." });
            }

            var yaExistian = ampliacion.CuotasOmitidas > 0
                ? $" {ampliacion.CuotasOmitidas} cuota(s) de esos meses ya existían y no se duplicaron."
                : string.Empty;
            var mensaje = ampliacion.Aviso ??
                $"Contrato ampliado con la adenda Nº {ampliacion.Numero}: ahora termina el {ampliacion.FechaFinNueva:dd/MM/yyyy} " +
                $"({ampliacion.NumeroMesesTotal} meses en total). Se generaron {ampliacion.CuotasGeneradas} cuota(s) por cobrar.{yaExistian}";

            return Ok(new { id = ampliacion.PadronId, ampliacion, message = mensaje });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    /// <summary>Las adendas de ampliación del contrato, para el historial y para volver a imprimirlas.</summary>
    [Modulo(13, 5014)]
    [HttpGet("{padronId:int}/ampliaciones")]
    public async Task<ActionResult<IReadOnlyList<AmpliacionDto>>> GetAmpliaciones(int padronId, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            return Ok(await _padronService.ListarAmpliacionesAsync(usuarioId, empresaId, padronId, cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpGet("para-gestionar")]
    public async Task<ActionResult<IReadOnlyList<PadronGestionItemDto>>> GetParaGestionar(CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var items = await _padronService.ListarParaGestionAsync(usuarioId, empresaId, cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPatch("{padronId:int}/pago-mensual")]
    public async Task<ActionResult> UpdatePagoMensual(int padronId, [FromBody] PadronPagoMensualDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var updated = await _padronService.ActualizarPagoMensualAsync(usuarioId, empresaId, padronId, dto.PagoMensual, dto.Moneda, cancellationToken);
            if (!updated)
            {
                return NotFound(new { message = "Registro no encontrado." });
            }

            return Ok(new { success = true });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPatch("{padronId:int}/situacion")]
    public async Task<ActionResult> UpdateSituacion(int padronId, [FromBody] PadronSituacionUpdateDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        if (dto is null || string.IsNullOrWhiteSpace(dto.Situacion))
        {
            return BadRequest(new { message = "Situacion es obligatoria." });
        }

        try
        {
            var updated = await _padronService.ActualizarSituacionAsync(usuarioId, empresaId, padronId, dto.Situacion, cancellationToken);
            if (!updated)
            {
                return NotFound(new { message = "Registro no encontrado." });
            }

            return Ok(new { success = true });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    private bool TryGetContext(out int usuarioId, out int empresaId, out ActionResult error)
    {
        usuarioId = 0;
        empresaId = 0;
        error = Unauthorized();

        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var empresaIdClaim = User.FindFirst("empresa_id")?.Value;

        if (!int.TryParse(userIdClaim, out usuarioId) || !int.TryParse(empresaIdClaim, out empresaId))
        {
            return false;
        }

        return true;
    }
}
