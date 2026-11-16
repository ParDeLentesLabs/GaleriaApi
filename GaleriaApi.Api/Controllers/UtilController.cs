using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/util")]
[Authorize(Policy = "AccessToken")]
// Utilidades sin datos de negocio (numero a letras, etc.).
[AccesoLibre]
public sealed class UtilController : ControllerBase
{
    /// <summary>Convierte un número a letras en español para impresión de recibos.</summary>
    [HttpGet("numero-a-letras")]
    public ActionResult<object> ConvertirNumeroALetras(
        [FromQuery] decimal numero,
        [FromQuery] string moneda = "S/.")
    {
        if (numero < 0 || numero > 999_999.99m)
            return BadRequest(new { message = "Número fuera de rango (0 – 999 999,99)." });

        return Ok(new { letras = NumeroALetras.Convertir(numero, moneda) });
    }
}
