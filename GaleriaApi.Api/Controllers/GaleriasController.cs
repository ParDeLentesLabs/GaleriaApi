using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Interfaces.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

/// <summary>
/// Accesos → Galerías: el SuperAdmin cambia la dirección, el teléfono de contacto y la foto de cada galería, y el orden en
/// que salen en las listas. Nada más (el
/// nombre, la razón social, el RUC y el estado no se cambian desde el sistema). Como el resto de Accesos que solo toca el
/// administrador supremo, va con la política <c>GestionAccesos</c> y fuera del control por módulos.
/// </summary>
[ApiController]
[Route("api/accesos/galerias")]
[Authorize(Policy = "GestionAccesos")]
public sealed class GaleriasController : ControllerBase
{
    /// <summary>La foto (2 MB) más el resto del formulario.</summary>
    private const long TopePeticion = 3L * 1024 * 1024;

    private readonly IGaleriasService _galerias;

    public GaleriasController(IGaleriasService galerias) => _galerias = galerias;

    private ActorAccesos Actor => ActorDeAccesos.Desde(User);

    [HttpGet]
    public async Task<ActionResult> Listar()
        => this.Resultado(await _galerias.ListarAsync(Actor));

    /// <summary>El orden en que salen las galerías en todas las listas (todas las activas, la primera arriba).</summary>
    [HttpPut("orden")]
    public async Task<ActionResult> GuardarOrden([FromBody] GuardarOrdenGaleriasRequestDto request)
        => this.Resultado(await _galerias.GuardarOrdenAsync(request, Actor));

    /// <summary>Dirección (obligatoria) y teléfono de contacto.</summary>
    [HttpPut("{empresaId:int}")]
    public async Task<ActionResult> ActualizarDatos(int empresaId, [FromBody] ActualizarGaleriaRequestDto request)
        => this.Resultado(await _galerias.ActualizarDatosAsync(empresaId, request, Actor));

    /// <summary>Sube la foto de la galería (JPG, PNG o WEBP, hasta 2 MB) y reemplaza a la anterior.</summary>
    [HttpPost("{empresaId:int}/foto")]
    [RequestSizeLimit(TopePeticion)]
    [RequestFormLimits(MultipartBodyLengthLimit = TopePeticion)]
    public async Task<ActionResult> SubirFoto(int empresaId, IFormFile? archivo)
    {
        if (archivo is null || archivo.Length == 0)
            return BadRequest(ApiResponse<EmpresaDto>.ErrorResponse("Elija la foto de la galería."));

        await using var stream = archivo.OpenReadStream();
        return this.Resultado(await _galerias.SubirFotoAsync(empresaId, stream, archivo.Length, Actor));
    }

    /// <summary>Quita la foto: la galería vuelve a la genérica.</summary>
    [HttpDelete("{empresaId:int}/foto")]
    public async Task<ActionResult> QuitarFoto(int empresaId)
        => this.Resultado(await _galerias.QuitarFotoAsync(empresaId, Actor));
}

/// <summary>
/// La foto de una galería para su tarjeta en la pantalla de elegir galería, donde todavía no hay galería elegida: por eso
/// acepta también el token de ingreso. Solo la ve quien puede entrar a esa galería (o el SuperAdmin).
/// </summary>
[ApiController]
[Route("api/auth/galerias")]
[Authorize(Policy = "PreAuthOrAccessToken")]
[AccesoLibre]
public sealed class GaleriaFotoController : ControllerBase
{
    private readonly IGaleriasService _galerias;

    public GaleriaFotoController(IGaleriasService galerias) => _galerias = galerias;

    [HttpGet("{empresaId:int}/foto")]
    public async Task<IActionResult> Foto(int empresaId)
    {
        var foto = await _galerias.AbrirFotoAsync(empresaId, ActorDeAccesos.Desde(User));
        if (foto is null) return NotFound();

        // La dirección lleva la versión de la foto (?v=…): una foto nueva cambia la dirección, así que se puede guardar.
        Response.Headers.CacheControl = "private, max-age=86400";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(foto.Value.Contenido, foto.Value.ContentType);
    }
}
