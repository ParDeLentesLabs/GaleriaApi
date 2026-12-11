using GaleriaApi.Api.Authorization;
using System.Security.Claims;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/cobranzas")]
[Authorize(Policy = "AccessToken")]
// Cobros y recibos.
[Modulo(30)]
public sealed class CobranzasController : ControllerBase
{
    private readonly ICobranzaService _cobranzaService;

    public CobranzasController(ICobranzaService cobranzaService)
    {
        _cobranzaService = cobranzaService;
    }

    /// <summary>Registra un pago (cobro) para una tienda.</summary>
    [HttpPost]
    public async Task<ActionResult<CobranzaResultDto>> RegistrarPago(
        [FromBody] RegistrarCobranzaDto dto,
        CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        var username = User.FindFirst(ClaimTypes.Name)?.Value
                    ?? User.FindFirst("username")?.Value
                    ?? "sistema";

        // Como el nivel 1 de FoxPro: el administrador puede registrar un cobro de otro día;
        // el cajero cobra siempre con la fecha de hoy.
        var puedeElegirFecha = Administracion.EsAdministrador(User);

        try
        {
            var result = await _cobranzaService.RegistrarPagoAsync(
                usuarioId, empresaId, dto, username, puedeElegirFecha, cancellationToken);
            return Ok(result);
        }
        catch (CajaCerradaException ex)
        {
            return Conflict(new { message = ex.Message, codigo = ex.Codigo });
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
            // Reglas de aplicación del pago a las cuotas (p. ej. asignar más de lo cobrado).
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Lista los movimientos de una tienda, opcionalmente filtrados por grupo.</summary>
    [HttpGet("movimientos")]
    public async Task<ActionResult<IReadOnlyList<MovimientoDto>>> ListarMovimientos(
        [FromQuery] string tienda,
        [FromQuery] string? grupo,
        CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        if (string.IsNullOrWhiteSpace(tienda))
            return BadRequest(new { message = "El parámetro 'tienda' es obligatorio." });

        try
        {
            var items = await _cobranzaService.ListarMovimientosAsync(
                usuarioId, empresaId, tienda.Trim(), grupo?.Trim(), cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>Busca un movimiento por número de recibo para reimprimir.</summary>
    [HttpGet("movimientos/recibo/{recibo}")]
    public async Task<ActionResult<MovimientoDto>> ObtenerPorRecibo(
        string recibo,
        CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var item = await _cobranzaService.ObtenerPorReciboAsync(
                usuarioId, empresaId, recibo, cancellationToken);

            return item is null
                ? NotFound(new { message = $"No se encontró el recibo '{recibo}'." })
                : Ok(item);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>
    /// Recibos para reimprimir con todo lo que imprime el recibo original. Acepta el número
    /// completo (CO-00014) o solo el número (14); con solo el número puede devolver uno por serie.
    /// Lo usan Cobranzas, Consulta de Cobranzas y Anulación de Recibos.
    /// </summary>
    [Modulo(30, 34, 36)]
    [HttpGet("recibos/impresion")]
    public async Task<ActionResult<IReadOnlyList<ReciboImpresionDto>>> BuscarReciboImpresion(
        [FromQuery] string? numero,
        CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var recibos = await _cobranzaService.BuscarReciboImpresionAsync(
                usuarioId, empresaId, numero ?? string.Empty, cancellationToken);

            return recibos.Count == 0
                ? NotFound(new { message = $"No se encontró el recibo {numero}." })
                : Ok(recibos);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Deudas mensuales pendientes de cobro para la tienda (Movimiento sin recibo).</summary>
    [HttpGet("deudas-pendientes")]
    public async Task<ActionResult<IReadOnlyList<DeudaPendienteDto>>> ObtenerDeudasPendientes(
        [FromQuery] string tienda,
        [FromQuery] int? reg,
        [FromQuery] string grupo = "ALQUILER",
        CancellationToken cancellationToken = default)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        if (string.IsNullOrWhiteSpace(tienda))
            return BadRequest(new { message = "El parámetro 'tienda' es obligatorio." });

        try
        {
            var items = await _cobranzaService.ObtenerDeudasPendientesAsync(
                usuarioId, empresaId, tienda.Trim(), reg, grupo, cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>
    /// Cuotas del contrato con su saldo y los pagos aplicados (incluidos los parciales).
    /// Es el historial que se imprime en la copia del cliente.
    /// </summary>
    [HttpGet("cuotas")]
    public async Task<ActionResult<IReadOnlyList<CuotaEstadoDto>>> ObtenerCuotas(
        [FromQuery] string tienda,
        [FromQuery] int? reg,
        [FromQuery] string grupo = "ALQUILER",
        CancellationToken cancellationToken = default)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        if (string.IsNullOrWhiteSpace(tienda))
            return BadRequest(new { message = "El parámetro 'tienda' es obligatorio." });

        try
        {
            var items = await _cobranzaService.ObtenerCuotasEstadoAsync(
                usuarioId, empresaId, tienda.Trim(), reg, grupo, cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>DNI principal (Padron) + DNIs usados en cobros anteriores para la tienda.</summary>
    [HttpGet("dnis-tienda")]
    public async Task<ActionResult<IReadOnlyList<DniTiendaDto>>> ObtenerDnisTienda(
        [FromQuery] string tienda,
        CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        if (string.IsNullOrWhiteSpace(tienda))
            return BadRequest(new { message = "El parámetro 'tienda' es obligatorio." });

        try
        {
            var items = await _cobranzaService.ObtenerDnisTiendaAsync(
                usuarioId, empresaId, tienda.Trim(), cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>Estado de cuenta combinado: cargos (CtaCte) + cobros (Movimiento).</summary>
    [HttpGet("estado-cuenta")]
    public async Task<ActionResult<IReadOnlyList<EstadoCuentaLineaDto>>> ObtenerEstadoCuenta(
        [FromQuery] string tienda,
        [FromQuery] int reg,
        [FromQuery] string grupo,
        CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        if (string.IsNullOrWhiteSpace(tienda))
            return BadRequest(new { message = "El parámetro 'tienda' es obligatorio." });

        if (string.IsNullOrWhiteSpace(grupo))
            return BadRequest(new { message = "El parámetro 'grupo' es obligatorio." });

        try
        {
            var items = await _cobranzaService.ObtenerEstadoCuentaAsync(
                usuarioId, empresaId, tienda.Trim(), reg, grupo.Trim(), cancellationToken);
            return Ok(items);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>Estado de cuenta filtrado por DNI (FoxPro: Ver Alquileres / Ver Deudas del Cliente).</summary>
    /// <summary>
    /// P-05: estados de cuenta para imprimir (FoxPro ctas.frx), sin emitir memorándum: de una tienda (o un contrato) o
    /// en lote (contratos vigentes, por piso, solo los que deben).
    /// </summary>
    [HttpGet("estados-cuenta")]
    public async Task<ActionResult<IReadOnlyList<MemorandumCartaDto>>> EstadosCuenta(
        [FromServices] IMemorandumService memorandumService,
        [FromQuery] string? grupo,
        [FromQuery] string? tienda,
        [FromQuery] int? reg,
        [FromQuery] string? piso,
        [FromQuery] bool soloConSaldo,
        CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            return Ok(await memorandumService.EstadosCuentaAsync(usuarioId, empresaId, grupo, tienda, reg, piso, soloConSaldo, cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("estado-cuenta-dni")]
    public async Task<ActionResult<IReadOnlyList<EstadoCuentaLineaDto>>> ObtenerEstadoCuentaPorDni(
        [FromQuery] string dni,
        [FromQuery] string? tienda,
        [FromQuery] string grupo = "ALQUILER",
        [FromQuery] bool soloTienda = true,
        [FromQuery] bool incluirAnulados = false,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        if (string.IsNullOrWhiteSpace(dni))
            return BadRequest(new { message = "El parámetro 'dni' es obligatorio." });

        try
        {
            var items = await _cobranzaService.ObtenerEstadoCuentaPorDniAsync(
                usuarioId, empresaId, dni.Trim(), tienda?.Trim() ?? string.Empty,
                grupo, soloTienda, incluirAnulados, cancellationToken);
            return Ok(items);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpGet("sobre")]
    public async Task<ActionResult<SobreDto>> ObtenerSobre(
        [FromQuery] string tienda,
        [FromQuery] int reg,
        [FromQuery] bool incluirAnulados = false,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        if (string.IsNullOrWhiteSpace(tienda))
            return BadRequest(new { message = "El parámetro 'tienda' es obligatorio." });

        try
        {
            var data = await _cobranzaService.ObtenerSobreAsync(
                usuarioId, empresaId, tienda.Trim(), reg, incluirAnulados, cancellationToken);
            return Ok(data);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>
    /// Historial de cobros registrados con filtros opcionales. Lo usan Cobranza (30), Anulación de recibos (34),
    /// Control de cobranza (36), Detalle de ingresos (3013) y Reporte por concepto (4027): con solo el 30,
    /// Contabilidad veía esos dos reportes en su menú y la API le respondía 403 (QA 123, B-01).
    /// </summary>
    [HttpGet("historial")]
    [Modulo(30, 34, 36, 3013, 4027)]
    public async Task<ActionResult<IReadOnlyList<HistorialCobranzaItemDto>>> ObtenerHistorial(
        [FromQuery] string? tienda,
        [FromQuery] string? piso,
        [FromQuery] string? busqueda,
        [FromQuery] string? grupo,
        [FromQuery] DateTime? fechaDesde,
        [FromQuery] DateTime? fechaHasta,
        [FromQuery] string? tipoOp = "I",
        [FromQuery] string? usuario = null,
        [FromQuery] bool incluirAnulados = false,
        [FromQuery] string? control = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var items = await _cobranzaService.ObtenerHistorialAsync(
                usuarioId, empresaId,
                string.IsNullOrWhiteSpace(tienda)   ? null : tienda.Trim(),
                string.IsNullOrWhiteSpace(piso)     ? null : piso.Trim(),
                string.IsNullOrWhiteSpace(busqueda) ? null : busqueda.Trim(),
                string.IsNullOrWhiteSpace(grupo)    ? null : grupo.Trim(),
                fechaDesde, fechaHasta,
                string.IsNullOrWhiteSpace(tipoOp)   ? "I"  : tipoOp.Trim().ToUpperInvariant(),
                string.IsNullOrWhiteSpace(usuario)  ? null : usuario.Trim(),
                incluirAnulados,
                string.IsNullOrWhiteSpace(control)  ? null : control.Trim(),
                cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>
    /// Control de Cobranza de Usuarios (FoxPro controlu, botón Grabar): el supervisor da por
    /// revisados los recibos de un cajero. Guarda la fecha y la hora de control.
    /// </summary>
    [Modulo(36)]
    [HttpPost("control")]
    public async Task<ActionResult> MarcarControl([FromBody] MarcarControlCobranzaDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        if (dto is null || dto.Ids.Count == 0)
            return BadRequest(new { message = "Seleccione al menos un recibo." });

        try
        {
            var cambiados = await _cobranzaService.MarcarControlAsync(
                usuarioId, empresaId, dto.Ids, dto.Marcar, cancellationToken);
            var message = dto.Marcar
                ? $"Se marcaron {cambiados} recibo(s) como revisados."
                : $"Se quitó la marca de {cambiados} recibo(s).";
            return Ok(new { cambiados, message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>
    /// Tiendas con saldo neto de deuda pendiente (FoxPro: botón DEUDORES).
    /// grupo = 'ALQUILER' | 'MANTENIMIENTO' | '' (ambos).
    /// </summary>
    // Es el reporte "Lista de Deudores" (4026), no la pantalla de cobranza: lo usa
    // tambien Contabilidad, que no tiene el modulo de Cobranzas.
    [Modulo(4026)]
    [HttpGet("deudores")]
    public async Task<ActionResult<IReadOnlyList<DeudorDto>>> ObtenerDeudores(
        [FromQuery] string? grupo,
        [FromQuery] bool incluirPorVencer = false,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var items = await _cobranzaService.ObtenerDeudoresAsync(
                usuarioId, empresaId,
                string.IsNullOrWhiteSpace(grupo) ? string.Empty : grupo.Trim(),
                incluirPorVencer,
                cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>
    /// Qué pasaría al anular un recibo: las cuotas que vuelven a deberse (y cuánto conservan de otros recibos), qué le pasa a la caja de su
    /// día y si ya estaba anulado. La pantalla de Anulación de Recibos lo muestra antes de pedir el motivo.
    /// </summary>
    [HttpGet("recibo/{recibo}/anulacion")]
    [Modulo(34)]
    public async Task<ActionResult<ResumenAnulacionReciboDto>> ObtenerResumenAnulacion(
        string recibo,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var resumen = await _cobranzaService.ObtenerResumenAnulacionReciboAsync(usuarioId, empresaId, recibo, cancellationToken);
            return resumen is null
                ? NotFound(new { message = $"No se encontró el recibo '{recibo}'." })
                : Ok(resumen);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>
    /// Los recibos de cobro anulados de un contrato (la tienda y, con <c>reg</c>, ese contrato), con quién, cuándo y por qué los anuló
    /// quien los anuló y los meses que pagaban. Lo usa «Ver anulados» en la Cobranza del contrato: el botón solo aparece si hay alguno.
    /// </summary>
    [HttpGet("anulados")]
    [Modulo(30, 34, 36)]
    public async Task<ActionResult<IReadOnlyList<ReciboAnuladoContratoDto>>> ObtenerAnuladosDeContrato(
        [FromQuery] string tienda,
        [FromQuery] int? reg,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        if (string.IsNullOrWhiteSpace(tienda))
            return BadRequest(new { message = "El parámetro 'tienda' es obligatorio." });

        try
        {
            var anulados = await _cobranzaService.ObtenerRecibosAnuladosDeContratoAsync(
                usuarioId, empresaId, tienda.Trim(), reg, cancellationToken);
            return Ok(anulados);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>
    /// Anula un recibo: marca Estado=0, deshace sus pagos a cuota, revierte SituacionActual y deja quién, cuándo y por qué lo anuló
    /// (<c>motivo</c> es opcional para el API; la pantalla lo exige).
    /// </summary>
    // Anular es del módulo 34 (Anulación de Recibos), no del 30: Cobranzas cobra pero no anula,
    // como el nivel 2 de FoxPro.
    [HttpDelete("recibo/{recibo}")]
    [Modulo(34)]
    public async Task<ActionResult<AnulacionResultDto>> AnularRecibo(
        string recibo,
        [FromQuery] string? motivo = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        var usuario = User.FindFirst(System.Security.Claims.ClaimTypes.Name)?.Value
                   ?? User.FindFirst("username")?.Value
                   ?? "sistema";

        try
        {
            var result = await _cobranzaService.AnularReciboAsync(
                usuarioId, empresaId, recibo, usuario, motivo, cancellationToken, Administracion.EsAdministrador(User));
            return Ok(result);
        }
        catch (CajaCerradaException ex)
        {
            return Conflict(new { message = ex.Message, codigo = ex.Codigo });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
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
            return false;

        return true;
    }
}
