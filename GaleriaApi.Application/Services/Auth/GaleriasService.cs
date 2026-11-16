using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Interfaces.Auth;
using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GaleriaApi.Application.Services.Auth;

/// <summary>
/// Datos de las galerías que el SuperAdmin cambia desde Accesos → Galerías: dirección, teléfono de contacto, foto y el orden
/// en que salen en las listas. Nada más:
/// el nombre, la razón social, el RUC y el estado siguen siendo solo de la base de datos. Cada cambio queda en
/// <c>dbo.AuditoriaSeguridad</c> con quién lo hizo, cuándo y qué había antes.
/// La dirección es también la del arrendador en los contratos que se imprimen desde ese momento.
/// </summary>
public sealed class GaleriasService : IGaleriasService
{
    public const int DireccionMinimo = 5;
    public const int DireccionMaximo = 250;
    public const int TelefonoMaximo = 40;
    public const int TelefonoDigitosMinimo = 6;

    private readonly IEmpresaRepository _empresas;
    private readonly IGaleriaDatosRepository _datos;
    private readonly IAuditoriaSeguridadRepository _auditoria;
    private readonly ILogger<GaleriasService> _logger;
    private readonly string _basePath;

    public GaleriasService(
        IEmpresaRepository empresas,
        IGaleriaDatosRepository datos,
        IAuditoriaSeguridadRepository auditoria,
        IHostEnvironment env,
        IConfiguration configuration,
        ILogger<GaleriasService> logger)
    {
        _empresas = empresas;
        _datos = datos;
        _auditoria = auditoria;
        _logger = logger;
        _basePath = Path.Combine(env.ContentRootPath, configuration["UploadSettings:BasePath"] ?? "uploads");
    }

    public async Task<ApiResponse<List<EmpresaDto>>> ListarAsync(ActorAccesos actor)
    {
        if (!actor.EsSuperAdmin) return SinAlcance<List<EmpresaDto>>();
        var empresas = await _empresas.ListarActivasAsync();
        // En el orden que fijó el SuperAdmin: el mismo de la pantalla de elegir galería.
        return ApiResponse<List<EmpresaDto>>.SuccessResponse(empresas.Select(Mapear).ToList());
    }

    public async Task<ApiResponse<List<EmpresaDto>>> GuardarOrdenAsync(GuardarOrdenGaleriasRequestDto request, ActorAccesos actor)
    {
        if (!actor.EsSuperAdmin) return SinAlcance<List<EmpresaDto>>();

        var pedido = request?.EmpresaIds ?? [];
        var actuales = await _empresas.ListarActivasAsync();
        var idsActuales = actuales.Select(e => e.EmpresaId).ToList();

        // Tiene que venir cada galería activa una sola vez: así no queda ninguna sin lugar ni se cuela una inactiva.
        if (pedido.Count != pedido.Distinct().Count())
            return ApiResponse<List<EmpresaDto>>.ErrorResponse("El orden repite una galería. Vuelva a cargar la página e intente de nuevo.");
        if (pedido.Count != idsActuales.Count || !pedido.ToHashSet().SetEquals(idsActuales))
            return ApiResponse<List<EmpresaDto>>.ErrorResponse("El orden no coincide con las galerías activas (puede que otra persona las haya cambiado). Vuelva a cargar la página e intente de nuevo.");

        if (pedido.SequenceEqual(idsActuales))
            return ApiResponse<List<EmpresaDto>>.SuccessResponse(actuales.Select(Mapear).ToList(), "No había cambios que guardar.");

        if (!await _datos.GuardarOrdenAsync(pedido))
            return ApiResponse<List<EmpresaDto>>.ErrorResponse("No se pudo guardar el orden: una de las galerías ya no está activa. Vuelva a cargar la página.");

        var porId = actuales.ToDictionary(e => e.EmpresaId);
        string Lista(IEnumerable<int> ids) => string.Join(", ", ids.Select((id, i) => $"{i + 1}. {Nombre(porId[id])}"));
        await _auditoria.RegistrarAsync(actor.UsuarioId, "GALERIAS_ORDEN_ACTUALIZADO", "Empresa", null,
            $"Orden de las galerías: «{Lista(idsActuales)}» → «{Lista(pedido)}».");

        var guardadas = await _empresas.ListarActivasAsync();
        return ApiResponse<List<EmpresaDto>>.SuccessResponse(guardadas.Select(Mapear).ToList(), "Orden de las galerías guardado.");
    }

    public async Task<ApiResponse<EmpresaDto>> ActualizarDatosAsync(int empresaId, ActualizarGaleriaRequestDto request, ActorAccesos actor)
    {
        if (!actor.EsSuperAdmin) return SinAlcance<EmpresaDto>();

        var (direccion, telefono, error) = Validar(request?.Direccion, request?.Telefono);
        if (error is not null) return ApiResponse<EmpresaDto>.ErrorResponse(error);

        var actual = await _empresas.ObtenerPorIdAsync(empresaId);
        if (actual is null || !actual.Activo) return ApiResponse<EmpresaDto>.ErrorResponse("No se encontró la galería o está inactiva.");

        var cambios = new List<string>();
        if (!string.Equals(actual.Direccion?.Trim(), direccion, StringComparison.Ordinal))
            cambios.Add($"Dirección: «{actual.Direccion ?? ""}» → «{direccion}»");
        if (!string.Equals(NullSiVacio(actual.Telefono?.Trim()), telefono, StringComparison.Ordinal))
            cambios.Add($"Teléfono: «{actual.Telefono ?? ""}» → «{telefono ?? ""}»");

        if (cambios.Count == 0)
            return ApiResponse<EmpresaDto>.SuccessResponse(Mapear(actual), "No había cambios que guardar.");

        if (!await _datos.ActualizarContactoAsync(empresaId, direccion!, telefono))
            return ApiResponse<EmpresaDto>.ErrorResponse("No se encontró la galería o está inactiva.");

        await _auditoria.RegistrarAsync(actor.UsuarioId, "GALERIA_DATOS_ACTUALIZADOS", "Empresa", empresaId.ToString(),
            $"{Nombre(actual)}. {string.Join(". ", cambios)}.");

        var guardada = await _empresas.ObtenerPorIdAsync(empresaId) ?? actual;
        return ApiResponse<EmpresaDto>.SuccessResponse(Mapear(guardada), "Datos de la galería guardados.");
    }

    public async Task<ApiResponse<EmpresaDto>> SubirFotoAsync(int empresaId, Stream contenido, long tamanioBytes, ActorAccesos actor)
    {
        if (!actor.EsSuperAdmin) return SinAlcance<EmpresaDto>();

        if (tamanioBytes <= 0) return ApiResponse<EmpresaDto>.ErrorResponse("Elija la foto de la galería.");
        if (tamanioBytes > FotoGaleria.TamanioMaximoBytes)
            return ApiResponse<EmpresaDto>.ErrorResponse("La foto pesa más de 2 MB. Use una foto más chica.");

        var actual = await _empresas.ObtenerPorIdAsync(empresaId);
        if (actual is null || !actual.Activo) return ApiResponse<EmpresaDto>.ErrorResponse("No se encontró la galería o está inactiva.");

        await using var copia = new MemoryStream();
        await contenido.CopyToAsync(copia);
        var bytes = copia.ToArray();
        if (bytes.Length == 0) return ApiResponse<EmpresaDto>.ErrorResponse("Elija la foto de la galería.");
        if (bytes.Length > FotoGaleria.TamanioMaximoBytes)
            return ApiResponse<EmpresaDto>.ErrorResponse("La foto pesa más de 2 MB. Use una foto más chica.");

        var tipo = FotoGaleria.TipoPorContenido(bytes);
        if (tipo is null) return ApiResponse<EmpresaDto>.ErrorResponse("Solo se aceptan fotos JPG, PNG o WEBP.");
        if (FotoGaleria.Medidas(bytes, tipo.Value.Ext) is null)
            return ApiResponse<EmpresaDto>.ErrorResponse(
                "La foto está incompleta o dañada, o mide más de 10 000 píxeles por lado. Ábrala y vuelva a guardarla como JPG o PNG.");

        var relativa = FotoGaleria.NuevaRuta(empresaId, tipo.Value.Ext);
        var absoluta = Path.Combine(_basePath, relativa.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(absoluta)!);
        await File.WriteAllBytesAsync(absoluta, bytes);

        try
        {
            if (!await _datos.ActualizarLogoAsync(empresaId, relativa))
            {
                BorrarSinFallar(absoluta);
                return ApiResponse<EmpresaDto>.ErrorResponse("No se encontró la galería o está inactiva.");
            }
        }
        catch
        {
            BorrarSinFallar(absoluta);
            throw;
        }

        // La foto anterior no se borra: queda en la carpeta y su ruta en la auditoría, por si hay que volver a ella.
        await _auditoria.RegistrarAsync(actor.UsuarioId, "GALERIA_FOTO_ACTUALIZADA", "Empresa", empresaId.ToString(),
            $"{Nombre(actual)}. Foto: «{actual.Logo ?? "genérica"}» → «{relativa}» ({bytes.Length / 1024} KB).");

        var guardada = await _empresas.ObtenerPorIdAsync(empresaId) ?? actual;
        return ApiResponse<EmpresaDto>.SuccessResponse(Mapear(guardada), "Foto de la galería guardada.");
    }

    public async Task<ApiResponse<EmpresaDto>> QuitarFotoAsync(int empresaId, ActorAccesos actor)
    {
        if (!actor.EsSuperAdmin) return SinAlcance<EmpresaDto>();

        var actual = await _empresas.ObtenerPorIdAsync(empresaId);
        if (actual is null || !actual.Activo) return ApiResponse<EmpresaDto>.ErrorResponse("No se encontró la galería o está inactiva.");
        if (string.IsNullOrWhiteSpace(actual.Logo))
            return ApiResponse<EmpresaDto>.SuccessResponse(Mapear(actual), "La galería ya usa la foto genérica.");

        if (!await _datos.ActualizarLogoAsync(empresaId, null))
            return ApiResponse<EmpresaDto>.ErrorResponse("No se encontró la galería o está inactiva.");

        await _auditoria.RegistrarAsync(actor.UsuarioId, "GALERIA_FOTO_QUITADA", "Empresa", empresaId.ToString(),
            $"{Nombre(actual)}. Foto: «{actual.Logo}» → genérica.");

        var guardada = await _empresas.ObtenerPorIdAsync(empresaId) ?? actual;
        return ApiResponse<EmpresaDto>.SuccessResponse(Mapear(guardada), "La galería vuelve a la foto genérica.");
    }

    public async Task<(byte[] Contenido, string ContentType)?> AbrirFotoAsync(int empresaId, ActorAccesos actor)
    {
        if (actor.UsuarioId is not int usuarioId) return null;
        if (!actor.EsSuperAdmin && !await _empresas.UsuarioTieneAccesoAsync(usuarioId, empresaId)) return null;

        var empresa = await _empresas.ObtenerPorIdAsync(empresaId);
        if (empresa is null || !FotoGaleria.EsRutaPropia(empresaId, empresa.Logo)) return null;

        var raiz = Path.GetFullPath(_basePath);
        var absoluta = Path.GetFullPath(Path.Combine(raiz, empresa.Logo!.Replace('/', Path.DirectorySeparatorChar)));
        // La ruta la arma la API, pero nunca se sirve nada fuera de la carpeta de archivos.
        if (!absoluta.StartsWith(raiz, StringComparison.OrdinalIgnoreCase) || !File.Exists(absoluta)) return null;

        var tipo = FotoGaleria.ContentTypeDe(Path.GetExtension(absoluta).TrimStart('.'));
        if (tipo is null) return null;
        return (await File.ReadAllBytesAsync(absoluta), tipo);
    }

    /// <summary>Dirección obligatoria (la usa el contrato) y teléfono opcional, solo con números y signos de teléfono.</summary>
    public static (string? Direccion, string? Telefono, string? Error) Validar(string? direccion, string? telefono)
    {
        var dir = string.Join(' ', (direccion ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (dir.Length < DireccionMinimo)
            return (null, null, $"Escriba la dirección de la galería (al menos {DireccionMinimo} caracteres): sale en los contratos.");
        if (dir.Length > DireccionMaximo)
            return (null, null, $"La dirección es muy larga (como máximo {DireccionMaximo} caracteres).");
        if (dir.Any(char.IsControl) || dir.Contains('<') || dir.Contains('>'))
            return (null, null, "La dirección tiene caracteres no permitidos.");

        var tel = NullSiVacio(string.Join(' ', (telefono ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
        if (tel is not null)
        {
            if (tel.Length > TelefonoMaximo)
                return (null, null, $"El teléfono es muy largo (como máximo {TelefonoMaximo} caracteres).");
            if (tel.Any(c => !char.IsAsciiDigit(c) && " +()-/".IndexOf(c) < 0))
                return (null, null, "El teléfono solo puede tener números, espacios y los signos + ( ) - /.");
            if (tel.Count(char.IsAsciiDigit) < TelefonoDigitosMinimo)
                return (null, null, $"El teléfono debe tener al menos {TelefonoDigitosMinimo} números.");
        }

        return (dir, tel, null);
    }

    public static EmpresaDto Mapear(Empresa e) => new()
    {
        EmpresaId = e.EmpresaId,
        RazonSocial = e.RazonSocial,
        NombreComercial = e.NombreComercial,
        Ruc = e.Ruc,
        Direccion = e.Direccion,
        Telefono = e.Telefono,
        Email = e.Email,
        Logo = FotoGaleria.UrlPublica(e.EmpresaId, e.Logo),
    };

    private static string Nombre(Empresa e) => string.IsNullOrWhiteSpace(e.NombreComercial) ? e.RazonSocial : e.NombreComercial!;

    private static string? NullSiVacio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private static ApiResponse<T> SinAlcance<T>()
    {
        var r = ApiResponse<T>.ErrorResponse("Solo el SuperAdmin cambia los datos de las galerías.");
        r.Codigo = CodigosApiResponse.SinAlcance;
        return r;
    }

    private void BorrarSinFallar(string ruta)
    {
        try { File.Delete(ruta); }
        catch (IOException ex) { _logger.LogWarning(ex, "No se pudo borrar la foto que no se llegó a guardar: {Ruta}", ruta); }
    }
}
