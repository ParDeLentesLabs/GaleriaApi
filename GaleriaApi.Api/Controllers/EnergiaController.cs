using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace GaleriaApi.Api.Controllers;

/// <summary>
/// Cálculo de consumo de energía eléctrica: lecturas de los medidores, los pasos para convertirlas
/// mes a mes y la deuda de cada inquilino (CtaCte E004). La lectura y la lectura manual también las
/// usa la Impresión de Lectura de Luz (módulo 18).
/// </summary>
[ApiController]
[Route("api/energia")]
[Authorize(Policy = "AccessToken")]
[Modulo(27)]
public sealed class EnergiaController : ControllerBase
{
    private readonly IEnergiaService _service;

    public EnergiaController(IEnergiaService service)
    {
        _service = service;
    }

    /// <summary>Tiendas activas con sus lecturas, el consumo y la deuda de energía del período.</summary>
    [HttpGet("calculo")]
    [Modulo(27, 18)]
    public Task<ActionResult<EnergiaCalculoDto>> Calculo([FromQuery] int mes, [FromQuery] int anno, CancellationToken ct) =>
        Ejecutar(empresaId => _service.ObtenerCalculoAsync(empresaId, mes, anno, ct));

    /// <summary>Guarda el factor (soles por kW) y el redondeo.</summary>
    [HttpPut("configuracion")]
    public Task<ActionResult<EnergiaConfiguracionDto>> Configuracion(
        [FromBody] EnergiaConfiguracionDto dto, CancellationToken ct) =>
        Ejecutar(empresaId => _service.GuardarConfiguracionAsync(empresaId, dto, ct));

    /// <summary>Escribe la L. Anterior, la L. Actual o la lectura manual de una tienda.</summary>
    // El campo (anterior, actual o manual) lo corrige Deuda de Energía (27); Lectura de Luz (18) solo carga la lectura manual.
    [HttpPut("lecturas/{padronId:int}")]
    [Modulo(27)]
    public Task<ActionResult<EnergiaFilaDto>> Lectura(
        int padronId, [FromQuery] int mes, [FromQuery] int anno,
        [FromBody] GuardarLecturaEnergiaDto dto, CancellationToken ct) =>
        Ejecutar(empresaId => _service.GuardarLecturaAsync(empresaId, padronId, mes, anno, dto, ct));

    /// <summary>Escribe varias lecturas manuales a la vez.</summary>
    [HttpPut("lecturas-manuales")]
    [Modulo(27, 18)]
    public Task<ActionResult<object>> LecturasManuales([FromBody] GuardarLecturasManualesDto dto, CancellationToken ct) =>
        Ejecutar<object>(async empresaId =>
        {
            var guardadas = await _service.GuardarLecturasManualesAsync(empresaId, dto, ct);
            return new { guardadas, message = $"{guardadas} lectura(s) manual(es) guardada(s)." };
        });

    /// <summary>Paso 2: la L. Actual pasa a L. Anterior en las tiendas que la tienen.</summary>
    [HttpPost("convertir/actual-en-anterior")]
    public Task<ActionResult<EnergiaConversionDto>> ConvertirActualEnAnterior(CancellationToken ct) =>
        Ejecutar(empresaId => _service.ConvertirActualEnAnteriorAsync(empresaId, ct));

    /// <summary>Paso 3: la lectura manual pasa a L. Actual en las tiendas con la L. Actual ya convertida.</summary>
    [HttpPost("convertir/manual-en-actual")]
    public Task<ActionResult<EnergiaConversionDto>> ConvertirManualEnActual(
        [FromBody] ConvertirLecturasDto dto, CancellationToken ct) =>
        Ejecutar(empresaId => _service.ConvertirManualEnActualAsync(empresaId, dto, ct));

    /// <summary>Genera la deuda de energía del período para las tiendas marcadas con consumo.</summary>
    [HttpPost("generar")]
    public Task<ActionResult<EnergiaGeneracionDto>> Generar([FromBody] GenerarDeudaEnergiaDto dto, CancellationToken ct) =>
        Ejecutar(empresaId => _service.GenerarDeudaAsync(empresaId, dto, ct));

    /// <summary>
    /// 400 si el pedido no es válido, 404 si la tienda no está en el padrón activo y 409 si el estado
    /// actual no lo permite (nada que convertir o generar, u otra conversión en curso).
    /// </summary>
    private async Task<ActionResult<T>> Ejecutar<T>(Func<int, Task<T>> accion)
    {
        var eid = User.FindFirst("empresa_id")?.Value;
        if (!int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out _) || !int.TryParse(eid, out var empresaId))
            return Unauthorized();

        try
        {
            return Ok(await accion(empresaId));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }
}
