using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GaleriaApi.Application.Services;

public sealed class LocalComercialService : ILocalComercialService
{
    private readonly ILocalComercialRepository _localRepository;
    private readonly IEmpresaRepository _empresaRepository;
    private readonly IPadronService _padronService;
    private readonly ITiendaDocumentoRepository _documentoRepository;
    private readonly IConfiguracionGaleriaRepository _configuracionRepository;
    private readonly IPisoRepository _pisoRepository;
    private readonly string _basePath;

    public LocalComercialService(
        ILocalComercialRepository localRepository,
        IEmpresaRepository empresaRepository,
        IPadronService padronService,
        ITiendaDocumentoRepository documentoRepository,
        IConfiguracionGaleriaRepository configuracionRepository,
        IPisoRepository pisoRepository,
        IHostEnvironment env,
        IConfiguration configuration)
    {
        _pisoRepository = pisoRepository;
        _localRepository = localRepository;
        _empresaRepository = empresaRepository;
        _padronService = padronService;
        _documentoRepository = documentoRepository;
        _configuracionRepository = configuracionRepository;
        _basePath = Path.Combine(env.ContentRootPath, configuration["UploadSettings:BasePath"] ?? "uploads");
    }

    public async Task<IReadOnlyList<LocalComercialDto>> ListarPorEmpresaAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        var items = await _localRepository.ListarPorEmpresaAsync(empresaId, cancellationToken);
        return items.Select(MapToDto).ToList();
    }

    public async Task<IReadOnlyList<LocalComercialDto>> ListarPorPisoAsync(int usuarioId, int empresaId, int pisoId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        var items = await _localRepository.ListarPorPisoAsync(empresaId, pisoId, cancellationToken);
        return items.Select(MapToDto).ToList();
    }

    public async Task<LocalComercialDto?> ObtenerPorIdAsync(int usuarioId, int empresaId, int tiendaId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        var local = await _localRepository.ObtenerPorIdAsync(tiendaId, cancellationToken);
        if (local is null || local.EmpresaId != empresaId) return null;
        return MapToDto(local);
    }

    public async Task<LocalComercialDto> CrearAsync(int usuarioId, int empresaId, LocalComercialSaveDto dto, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);

        if (await _localRepository.ExisteCodigoAsync(empresaId, dto.Codigo, null, cancellationToken))
            throw new InvalidOperationException($"Ya existe una tienda con el número '{dto.Codigo}' en esta galería.");
        await ValidarPisoAsync(empresaId, dto.PisoId, cancellationToken);

        var local = MapToEntity(dto, empresaId);
        var id = await _localRepository.CrearAsync(empresaId, local, cancellationToken);

        var created = await _localRepository.ObtenerPorIdAsync(id, cancellationToken);
        return MapToDto(created!);
    }

    public async Task<LocalComercialDto?> ActualizarAsync(int usuarioId, int empresaId, int tiendaId, LocalComercialSaveDto dto, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);

        var existing = await _localRepository.ObtenerPorIdAsync(tiendaId, cancellationToken);
        if (existing is null || existing.EmpresaId != empresaId) return null;

        if (await _localRepository.ExisteCodigoAsync(empresaId, dto.Codigo, tiendaId, cancellationToken))
            throw new InvalidOperationException($"Ya existe otra tienda con el número '{dto.Codigo}' en esta galería.");
        await ValidarPisoAsync(empresaId, dto.PisoId, cancellationToken);

        var local = MapToEntity(dto, empresaId);
        var updated = await _localRepository.ActualizarAsync(empresaId, tiendaId, local, cancellationToken);
        if (!updated) return null;

        try
        {
            await _padronService.SincronizarPagoMensualAsync(usuarioId, empresaId, tiendaId, local.PagoMensual, local.Moneda, cancellationToken);
        }
        catch
        {
            // Sync with padrón is desirable but not critical for the local update operation.
        }

        var result = await _localRepository.ObtenerPorIdAsync(tiendaId, cancellationToken);
        return result is null ? null : MapToDto(result);
    }

    public async Task<bool> EliminarAsync(int usuarioId, int empresaId, int tiendaId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        var existing = await _localRepository.ObtenerPorIdAsync(tiendaId, cancellationToken);
        if (existing is null || existing.EmpresaId != empresaId) return false;
        return await _localRepository.EliminarAsync(empresaId, tiendaId, cancellationToken);
    }

    private async Task ValidarAccesoAsync(int usuarioId, int empresaId)
    {
        var tieneAcceso = await _empresaRepository.UsuarioTieneAccesoAsync(usuarioId, empresaId);
        if (!tieneAcceso)
            throw new UnauthorizedAccessException("Usuario sin acceso a la galería seleccionada.");
    }

    private static LocalComercial MapToEntity(LocalComercialSaveDto dto, int empresaId) => new()
    {
        EmpresaId = empresaId,
        Codigo = dto.Codigo.Trim(),
        Reg = dto.Reg,
        PisoId = dto.PisoId,
        PisoTexto = dto.PisoTexto?.Trim(),
        Nombre = dto.Nombre?.Trim(),
        Ruc = dto.Ruc?.Trim(),
        Dni = dto.Dni?.Trim(),
        RepresentanteLegal = dto.RepresentanteLegal?.Trim(),
        Telefono = dto.Telefono?.Trim(),
        Celular = dto.Celular?.Trim(),
        Direccion = dto.Direccion?.Trim(),
        Metraje = dto.Metraje,
        FechaInicio = dto.FechaInicio,
        FechaFin = dto.FechaFin,
        PagoMensual = dto.PagoMensual,
        Moneda = dto.Moneda?.Trim(),
        Situacion = dto.Situacion?.Trim(),
        Activo = dto.Activo,
        TiendaLibre = dto.TiendaLibre,
        Upe = dto.Upe?.Trim(),
        PartidaElectronica = dto.PartidaElectronica?.Trim(),
        CancelaAl = dto.CancelaAl?.Trim(),
        CancelaMa = dto.CancelaMa?.Trim(),
        Orden = dto.Orden,
        OrdenP = dto.OrdenP?.Trim(),
        CreatedAt = DateTime.UtcNow,
        Version = dto.Version,
    };

    private static LocalComercialDto MapToDto(LocalComercial l) => new()
    {
        TiendaId = l.TiendaId,
        EmpresaId = l.EmpresaId,
        PisoId = l.PisoId,
        PisoTexto = l.PisoTexto,
        Codigo = l.Codigo,
        Reg = l.Reg,
        Nombre = l.Nombre,
        Ruc = l.Ruc,
        Dni = l.Dni,
        RepresentanteLegal = l.RepresentanteLegal,
        Telefono = l.Telefono,
        Celular = l.Celular,
        Direccion = l.Direccion,
        Metraje = l.Metraje,
        FechaInicio = l.FechaInicio,
        FechaFin = l.FechaFin,
        PagoMensual = l.PagoMensual,
        Moneda = l.Moneda,
        Situacion = l.Situacion,
        Activo = l.Activo,
        TiendaLibre = l.TiendaLibre,
        Upe = l.Upe,
        PartidaElectronica = l.PartidaElectronica,
        CancelaAl = l.CancelaAl,
        CancelaMa = l.CancelaMa,
        Orden = l.Orden,
        OrdenP = l.OrdenP,
        CreatedAt = l.CreatedAt,
        Version = l.Version,
    };

    // ── Propietarios ──────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<LocalComercialPropietarioDto>> ListarPropietariosAsync(int usuarioId, int empresaId, int tiendaId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        await ValidarTiendaDeEmpresaAsync(tiendaId, empresaId, cancellationToken);
        var items = await _localRepository.ListarPropietariosAsync(tiendaId, cancellationToken);
        return items.Select(MapPropietarioToDto).ToList();
    }

    public async Task<LocalComercialPropietarioDto> AgregarPropietarioAsync(int usuarioId, int empresaId, int tiendaId, LocalComercialPropietarioSaveDto dto, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        await ValidarTiendaDeEmpresaAsync(tiendaId, empresaId, cancellationToken);

        var propietario = new LocalComercialPropietario
        {
            TiendaId           = tiendaId,
            TipoPersona        = dto.TipoPersona?.Trim() ?? "natural",
            RazonSocial        = dto.RazonSocial?.Trim(),
            Ruc                = dto.Ruc?.Trim(),
            Dni                = dto.Dni?.Trim(),
            RepresentanteLegal = dto.RepresentanteLegal?.Trim(),
            Telefono           = dto.Telefono?.Trim(),
            Celular            = dto.Celular?.Trim(),
            Direccion          = dto.Direccion?.Trim(),
            Orden              = dto.Orden,
            FechaCreacion      = DateTime.UtcNow,
        };

        var id = await _localRepository.AgregarPropietarioAsync(propietario, cancellationToken);
        var created = await _localRepository.ObtenerPropietarioAsync(id, tiendaId, cancellationToken);
        return MapPropietarioToDto(created!);
    }

    public async Task<LocalComercialPropietarioDto?> ActualizarPropietarioAsync(int usuarioId, int empresaId, int tiendaId, int propietarioId, LocalComercialPropietarioSaveDto dto, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        await ValidarTiendaDeEmpresaAsync(tiendaId, empresaId, cancellationToken);

        var existing = await _localRepository.ObtenerPropietarioAsync(propietarioId, tiendaId, cancellationToken);
        if (existing is null) return null;

        var propietario = new LocalComercialPropietario
        {
            PropietarioId      = propietarioId,
            TiendaId           = tiendaId,
            TipoPersona        = dto.TipoPersona?.Trim() ?? "natural",
            RazonSocial        = dto.RazonSocial?.Trim(),
            Ruc                = dto.Ruc?.Trim(),
            Dni                = dto.Dni?.Trim(),
            RepresentanteLegal = dto.RepresentanteLegal?.Trim(),
            Telefono           = dto.Telefono?.Trim(),
            Celular            = dto.Celular?.Trim(),
            Direccion          = dto.Direccion?.Trim(),
            Orden              = dto.Orden,
            FechaCreacion      = existing.FechaCreacion,
        };

        var updated = await _localRepository.ActualizarPropietarioAsync(propietario, cancellationToken);
        if (!updated) return null;

        var result = await _localRepository.ObtenerPropietarioAsync(propietarioId, tiendaId, cancellationToken);
        return result is null ? null : MapPropietarioToDto(result);
    }

    public async Task<bool> EliminarPropietarioAsync(int usuarioId, int empresaId, int tiendaId, int propietarioId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        await ValidarTiendaDeEmpresaAsync(tiendaId, empresaId, cancellationToken);
        return await _localRepository.EliminarPropietarioAsync(propietarioId, tiendaId, cancellationToken);
    }

    public async Task<LocalComercialDto?> VerificarCodigoAsync(int usuarioId, int empresaId, string codigo, int? excluirId, CancellationToken ct = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        if (string.IsNullOrWhiteSpace(codigo)) return null;
        var limpio = codigo.Trim();
        // La misma regla que al grabar (CrearAsync / ActualizarAsync), para que el aviso del
        // formulario nunca contradiga al guardado.
        if (!await _localRepository.ExisteCodigoAsync(empresaId, limpio, excluirId, ct)) return null;
        var local = await _localRepository.ObtenerPorCodigoAsync(empresaId, limpio, ct);
        // Con códigos repetidos heredados, la búsqueda puede devolver la misma tienda que se edita.
        return local is null || local.TiendaId == excluirId
            ? new LocalComercialDto { EmpresaId = empresaId, Codigo = limpio }
            : MapToDto(local);
    }

    private async Task ValidarTiendaDeEmpresaAsync(int tiendaId, int empresaId, CancellationToken cancellationToken)
    {
        var local = await _localRepository.ObtenerPorIdAsync(tiendaId, cancellationToken);
        if (local is null || local.EmpresaId != empresaId)
            throw new UnauthorizedAccessException("El local no pertenece a la galería seleccionada.");
    }

    private static LocalComercialPropietarioDto MapPropietarioToDto(LocalComercialPropietario p) => new()
    {
        PropietarioId      = p.PropietarioId,
        TiendaId           = p.TiendaId,
        TipoPersona        = p.TipoPersona,
        RazonSocial        = p.RazonSocial,
        Ruc                = p.Ruc,
        Dni                = p.Dni,
        RepresentanteLegal = p.RepresentanteLegal,
        Telefono           = p.Telefono,
        Celular            = p.Celular,
        Direccion          = p.Direccion,
        Orden              = p.Orden,
    };

    // ── Documentos ────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<TiendaDocumentoDto>> ListarDocumentosAsync(int usuarioId, int empresaId, int tiendaId, CancellationToken ct = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        await ValidarTiendaDeEmpresaAsync(tiendaId, empresaId, ct);
        var items = await _documentoRepository.ListarPorTiendaAsync(tiendaId, empresaId, ct);
        return items.Select(MapDocumentoToDto).ToList();
    }

    public async Task<TiendaDocumentoDto> SubirDocumentoAsync(int usuarioId, int empresaId, int tiendaId, Stream contenido, string nombreOriginal, string contentType, long tamanioBytes, string tipo, CancellationToken ct = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        await ValidarTiendaDeEmpresaAsync(tiendaId, empresaId, ct);

        var config = await _configuracionRepository.ObtenerPorEmpresaAsync(empresaId, ct);
        var maxMB = config?.DocTamanioMaximoMB ?? 10;
        var maxImagenes = config?.DocMaxImagenes ?? 10;
        var maxPDFs = config?.DocMaxPDFs ?? 1;
        var tiposPermitidos = (config?.DocTiposImagenPermitidos ?? "jpg,jpeg,png,webp")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (tamanioBytes > maxMB * 1024L * 1024L)
            throw new InvalidOperationException($"El archivo excede el tamaño máximo permitido de {maxMB} MB.");

        var esPdf = contentType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase);
        var ext = esPdf ? "pdf" : ObtenerExtensionDeContentType(contentType);

        if (esPdf)
        {
            if (tipo.Equals("PRINCIPAL", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("El documento principal debe ser una imagen, no un PDF.");
        }
        else
        {
            if (!tiposPermitidos.Contains(ext, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Tipo de imagen no permitido. Se aceptan: {string.Join(", ", tiposPermitidos)}.");
        }

        if (tipo.Equals("PRINCIPAL", StringComparison.OrdinalIgnoreCase))
        {
            var existentes = await _documentoRepository.ListarPorTiendaAsync(tiendaId, empresaId, ct);
            var principalActivo = existentes.Where(d => d.Tipo == "PRINCIPAL")
                .Any(d => File.Exists(Path.Combine(_basePath, d.RutaRelativa.Replace('/', Path.DirectorySeparatorChar))));
            if (principalActivo)
                throw new InvalidOperationException("Ya existe un documento principal para esta tienda. Elimínelo primero.");
        }
        else
        {
            var todos = await _documentoRepository.ListarPorTiendaAsync(tiendaId, empresaId, ct);
            if (esPdf)
            {
                var pdfsExistentes = todos.Count(d =>
                    d.ContentType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase) &&
                    d.Tipo == "ADJUNTO" &&
                    File.Exists(Path.Combine(_basePath, d.RutaRelativa.Replace('/', Path.DirectorySeparatorChar))));
                if (pdfsExistentes >= maxPDFs)
                    throw new InvalidOperationException($"Se alcanzó el límite de {maxPDFs} PDF(s) por tienda.");
            }
            else
            {
                var imagenesExistentes = todos.Count(d =>
                    d.Tipo == "ADJUNTO" &&
                    !d.ContentType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(Path.Combine(_basePath, d.RutaRelativa.Replace('/', Path.DirectorySeparatorChar))));
                if (imagenesExistentes >= maxImagenes)
                    throw new InvalidOperationException($"Se alcanzó el límite de {maxImagenes} imágenes adjuntas por tienda.");
            }
        }

        var nombreArchivo = $"{Guid.NewGuid():N}.{ext}";
        var rutaRelativa = Path.Combine("tiendas", empresaId.ToString(), tiendaId.ToString(), nombreArchivo).Replace('\\', '/');
        var rutaAbsoluta = Path.Combine(_basePath, "tiendas", empresaId.ToString(), tiendaId.ToString(), nombreArchivo);

        Directory.CreateDirectory(Path.GetDirectoryName(rutaAbsoluta)!);
        await using (var fs = File.Create(rutaAbsoluta))
            await contenido.CopyToAsync(fs, ct);

        var doc = new TiendaDocumento
        {
            TiendaId       = tiendaId,
            UsuarioId      = usuarioId,
            Tipo           = tipo.ToUpperInvariant(),
            NombreOriginal = nombreOriginal,
            NombreArchivo  = nombreArchivo,
            RutaRelativa   = rutaRelativa,
            ContentType    = contentType,
            TamanioBytes   = tamanioBytes,
            FechaCreacion  = DateTime.UtcNow,
        };

        var id = await _documentoRepository.CrearAsync(doc, ct);
        doc.TiendaDocumentoId = id;
        return MapDocumentoToDto(doc);
    }

    public async Task<(TiendaDocumentoDto doc, Stream stream)?> ObtenerArchivoAsync(int usuarioId, int empresaId, int tiendaId, int docId, CancellationToken ct = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);

        var doc = await _documentoRepository.ObtenerPorIdAsync(docId, tiendaId, empresaId, ct);
        if (doc is null) return null;

        var rutaAbsoluta = Path.Combine(_basePath, doc.RutaRelativa.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(rutaAbsoluta)) return null;

        var stream = File.OpenRead(rutaAbsoluta);
        return (MapDocumentoToDto(doc), stream);
    }

    public async Task<bool> EliminarDocumentoAsync(int usuarioId, int empresaId, int tiendaId, int docId, CancellationToken ct = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);

        var doc = await _documentoRepository.ObtenerPorIdAsync(docId, tiendaId, empresaId, ct);
        if (doc is null) return false;

        var eliminado = await _documentoRepository.EliminarAsync(docId, tiendaId, empresaId, ct);
        if (eliminado)
        {
            var rutaAbsoluta = Path.Combine(_basePath, doc.RutaRelativa.Replace('/', Path.DirectorySeparatorChar));
            try { File.Delete(rutaAbsoluta); } catch (IOException) { }
        }
        return eliminado;
    }


    private static string ObtenerExtensionDeContentType(string contentType) => contentType.ToLowerInvariant() switch
    {
        "image/jpeg"    => "jpg",
        "image/jpg"     => "jpg",
        "image/png"     => "png",
        "image/webp"    => "webp",
        "image/gif"     => "gif",
        "image/bmp"     => "bmp",
        "image/tiff"    => "tiff",
        _               => contentType.Contains('/') ? contentType.Split('/')[1] : "bin",
    };

    private static TiendaDocumentoDto MapDocumentoToDto(TiendaDocumento d) => new()
    {
        TiendaDocumentoId = d.TiendaDocumentoId,
        TiendaId          = d.TiendaId,
        UsuarioId         = d.UsuarioId,
        Tipo              = d.Tipo,
        NombreOriginal    = d.NombreOriginal,
        NombreArchivo     = d.NombreArchivo,
        RutaRelativa      = d.RutaRelativa,
        ContentType       = d.ContentType,
        TamanioBytes      = d.TamanioBytes,
        FechaCreacion     = d.FechaCreacion,
    };

    /// <summary>El piso tiene que ser de la misma galería: antes un local nuevo podía quedar en un piso de otra (B-20).</summary>
    private async Task ValidarPisoAsync(int empresaId, int? pisoId, CancellationToken cancellationToken)
    {
        if (pisoId is not { } id)
        {
            return;
        }

        var piso = await _pisoRepository.ObtenerPorIdAsync(id, cancellationToken);
        if (piso is null || piso.EmpresaId != empresaId)
            throw new InvalidOperationException("El piso elegido no es de esta galería: vuelva a elegirlo.");
    }
}
