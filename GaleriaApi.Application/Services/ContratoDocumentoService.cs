using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using QuestPDF.Infrastructure;

namespace GaleriaApi.Application.Services;

public sealed class ContratoDocumentoService : IContratoDocumentoService
{
    /// <summary>Tope de cada archivo firmado. El nginx del servidor deja pasar 25 MB por petición.</summary>
    public const int TamanioMaximoMB = 20;

    /// <summary>Archivos firmados (sin quitar) que puede tener un contrato: escaneos por hoja más las adendas.</summary>
    public const int MaximoArchivos = 30;

    public const int MotivoQuitarMinimo = 5;
    public const int MotivoQuitarMaximo = 400;

    /// <summary>Autor de la versión 1 cuando la galería nunca guardó su plantilla y se usa la de fábrica.</summary>
    private const string AutorPlantillaInicial = "Sistema (plantilla inicial)";

    private readonly IContratoDocumentoRepository _repo;
    private readonly IEmpresaRepository _empresaRepo;
    private readonly IPadronRepository _padronRepo;
    private readonly string _basePath;

    public ContratoDocumentoService(
        IContratoDocumentoRepository repo,
        IEmpresaRepository empresaRepo,
        IPadronRepository padronRepo,
        IHostEnvironment env,
        IConfiguration configuration)
    {
        _repo        = repo;
        _empresaRepo = empresaRepo;
        _padronRepo  = padronRepo;
        _basePath    = Path.Combine(env.ContentRootPath, configuration["UploadSettings:BasePath"] ?? "uploads");
        // QuestPDF Community License (gratuita)
        QuestPDF.Settings.License = LicenseType.Community;
    }

    // ── generación WORD ──────────────────────────────────────────────────────────
    public async Task<byte[]> GenerarWordAsync(int usuarioId, int empresaId, int padronId, string? usuario, CancellationToken ct = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);

        var datos     = await _repo.ObtenerDatosContratoAsync(empresaId, padronId, ct)
                        ?? throw new KeyNotFoundException($"Contrato {padronId} no encontrado.");
        var clausulas = await ClausulasDelContratoAsync(empresaId, padronId, ct);
        var docx      = WordGenerator.Generar(datos, clausulas);

        await _repo.RegistrarDescargaAsync(empresaId, padronId, "WORD", usuario, ct);
        return docx;
    }

    // ── generación PDF ───────────────────────────────────────────────────────────
    public async Task<byte[]> GenerarPdfAsync(int usuarioId, int empresaId, int padronId, string? usuario, CancellationToken ct = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);

        var datos     = await _repo.ObtenerDatosContratoAsync(empresaId, padronId, ct)
                        ?? throw new KeyNotFoundException($"Contrato {padronId} no encontrado.");
        var clausulas = await ClausulasDelContratoAsync(empresaId, padronId, ct);
        var pdf       = PdfGenerator.Generar(datos, clausulas);

        await _repo.RegistrarDescargaAsync(empresaId, padronId, "PDF", usuario, ct);
        return pdf;
    }

    /// <summary>
    /// Las cláusulas con que se imprime el contrato: las de la versión de la plantilla que tiene fijada. Un contrato de antes
    /// de las versiones se queda, la primera vez que se imprime, con la vigente en ese momento; desde entonces no cambia
    /// aunque la plantilla se modifique.
    /// </summary>
    private async Task<List<ClausulaContrato>> ClausulasDelContratoAsync(int empresaId, int padronId, CancellationToken ct)
    {
        var fijada = await _repo.ObtenerPlantillaDeContratoAsync(empresaId, padronId, ct);
        if (fijada is null)
        {
            await FijarPlantillaInternoAsync(empresaId, padronId, "PRIMERA_IMPRESION", ct);
            fijada = await _repo.ObtenerPlantillaDeContratoAsync(empresaId, padronId, ct);
        }

        return fijada?.Version.Clausulas ?? (await ObtenerODefaultAsync(empresaId, ct)).Clausulas;
    }

    // ── adenda de ampliación de plazo (Word y PDF) ───────────────────────────────
    public async Task<byte[]> GenerarAdendaWordAsync(int usuarioId, int empresaId, int padronId, int ampliacionId, string? usuario, CancellationToken ct = default)
    {
        var (datos, adenda) = await DatosAdendaAsync(usuarioId, empresaId, padronId, ampliacionId, ct);
        var docx = WordGenerator.GenerarAdenda(datos, adenda);
        await _repo.RegistrarDescargaAsync(empresaId, padronId, "ADENDA_DOC", usuario, ct);
        return docx;
    }

    public async Task<byte[]> GenerarAdendaPdfAsync(int usuarioId, int empresaId, int padronId, int ampliacionId, string? usuario, CancellationToken ct = default)
    {
        var (datos, adenda) = await DatosAdendaAsync(usuarioId, empresaId, padronId, ampliacionId, ct);
        var pdf = PdfGenerator.GenerarAdenda(datos, adenda);
        await _repo.RegistrarDescargaAsync(empresaId, padronId, "ADENDA_PDF", usuario, ct);
        return pdf;
    }

    private async Task<(ContratoData Datos, AmpliacionContrato Adenda)> DatosAdendaAsync(
        int usuarioId, int empresaId, int padronId, int ampliacionId, CancellationToken ct)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        var datos  = await _repo.ObtenerDatosContratoAsync(empresaId, padronId, ct)
                     ?? throw new KeyNotFoundException($"Contrato {padronId} no encontrado.");
        var adenda = (await _padronRepo.ListarAmpliacionesAsync(empresaId, padronId, ampliacionId, ct)).FirstOrDefault()
                     ?? throw new KeyNotFoundException($"La adenda {ampliacionId} no es de este contrato.");
        return (datos, adenda);
    }

    private async Task ValidarAccesoAsync(int usuarioId, int empresaId)
    {
        if (!await _empresaRepo.UsuarioTieneAccesoAsync(usuarioId, empresaId))
            throw new UnauthorizedAccessException("Usuario sin acceso a la galeria seleccionada.");
    }

    // ── plantilla y sus versiones ────────────────────────────────────────────────
    public async Task<PlantillaContratoDto> ObtenerPlantillaAsync(int empresaId, CancellationToken ct = default)
    {
        // Lo que se edita es la última versión; sin versiones todavía, la plantilla guardada o la de fábrica.
        var vigente = await _repo.ObtenerVersionVigenteAsync(empresaId, ct);
        if (vigente is not null)
        {
            return new PlantillaContratoDto(
                vigente.Clausulas.Select(c => new ClausulaDto(c.Numero, c.Cuerpo)).ToList(),
                vigente.FechaRegistro,
                vigente.Usuario,
                vigente.Version);
        }

        var p = await ObtenerODefaultAsync(empresaId, ct);
        return new PlantillaContratoDto(
            p.Clausulas.Select(c => new ClausulaDto(c.Numero, c.Cuerpo)).ToList(),
            p.FechaModificacion == default ? null : p.FechaModificacion,
            p.ModificadoPor,
            null);
    }

    public async Task<GuardarPlantillaResultadoDto> GuardarPlantillaAsync(int empresaId, GuardarPlantillaDto dto, string? usuario, CancellationToken ct = default)
    {
        // Una plantilla vacía (o con cláusulas en blanco) dejaba todos los contratos impresos sin texto (B-08 del CODIGO 123).
        var lista = dto.Clausulas ?? [];
        if (lista.Count == 0)
            throw new ArgumentException("La plantilla necesita sus cláusulas: sin ellas todos los contratos salen en blanco.");
        var vacia = lista.FirstOrDefault(c => string.IsNullOrWhiteSpace(c.Cuerpo));
        if (vacia is not null)
            throw new ArgumentException($"La cláusula {vacia.Numero} está vacía: escriba su texto o quítela.");

        var clausulas = lista
            .Select(c => new ClausulaContrato { Numero = c.Numero, Cuerpo = c.Cuerpo })
            .ToList();

        // La plantilla que regía hasta hoy queda como versión (la de fábrica, si nunca se guardó otra), para que los
        // contratos ya registrados sigan imprimiéndose con ella.
        var anterior = await AsegurarVersionAsync(empresaId, ct);
        var nueva = await _repo.GuardarVersionAsync(empresaId, clausulas, usuario, soloSiNoHay: false, ct);
        return new GuardarPlantillaResultadoDto(nueva.Version, nueva.Version != anterior.Version);
    }

    public async Task<List<PlantillaVersionDto>> ListarVersionesAsync(int empresaId, CancellationToken ct = default)
    {
        var lista = await _repo.ListarVersionesAsync(empresaId, ct);
        return lista.Select(v => new PlantillaVersionDto(v.Version, v.FechaRegistro, v.Usuario, v.Contratos)).ToList();
    }

    public async Task<PlantillaVersionDetalleDto?> ObtenerVersionAsync(int empresaId, int version, CancellationToken ct = default)
    {
        var v = await _repo.ObtenerVersionAsync(empresaId, version, ct);
        return v is null
            ? null
            : new PlantillaVersionDetalleDto(v.Version, v.FechaRegistro, v.Usuario,
                v.Clausulas.Select(c => new ClausulaDto(c.Numero, c.Cuerpo)).ToList());
    }

    public async Task FijarPlantillaAsync(int empresaId, int padronId, string origen, CancellationToken ct = default)
        => await FijarPlantillaInternoAsync(empresaId, padronId, origen, ct);

    private async Task FijarPlantillaInternoAsync(int empresaId, int padronId, string origen, CancellationToken ct)
    {
        await AsegurarVersionAsync(empresaId, ct);
        await _repo.FijarPlantillaAsync(empresaId, padronId, origen, ct);
    }

    /// <summary>La versión vigente; si la galería todavía no tiene ninguna, su plantilla actual pasa a ser la versión 1.</summary>
    private async Task<PlantillaContratoVersion> AsegurarVersionAsync(int empresaId, CancellationToken ct)
    {
        var vigente = await _repo.ObtenerVersionVigenteAsync(empresaId, ct);
        if (vigente is not null) return vigente;

        var actual = await ObtenerODefaultAsync(empresaId, ct);
        var autor = actual.Id == 0 ? AutorPlantillaInicial : actual.ModificadoPor;
        return await _repo.GuardarVersionAsync(empresaId, actual.Clausulas, autor, soloSiNoHay: true, ct);
    }

    public async Task<List<ContratoDescargaDto>> ListarDescargasAsync(int usuarioId, int empresaId, int padronId, CancellationToken ct = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        var list = await _repo.ListarDescargasAsync(empresaId, padronId, ct);
        return list.Select(d => new ContratoDescargaDto(d.Id, d.TipoArchivo, d.FechaDescarga, d.Usuario)).ToList();
    }

    // ── documentos del contrato: versión de la plantilla y contrato firmado ─────
    public async Task<ContratoDocumentosDto> ObtenerDocumentosAsync(int usuarioId, int empresaId, int padronId, CancellationToken ct = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        _ = await _repo.ObtenerDatosContratoAsync(empresaId, padronId, ct)
            ?? throw new KeyNotFoundException($"Contrato {padronId} no encontrado.");

        var fijada  = await _repo.ObtenerPlantillaDeContratoAsync(empresaId, padronId, ct);
        var vigente = await _repo.ObtenerVersionVigenteAsync(empresaId, ct);
        var archivos = await _repo.ListarArchivosAsync(empresaId, padronId, incluirQuitados: true, ct);

        return new ContratoDocumentosDto(
            fijada?.Version.Version,
            fijada?.Version.FechaRegistro,
            fijada?.Origen,
            fijada?.FechaRegistro,
            vigente?.Version,
            archivos.Where(a => !a.Quitado).Select(MapArchivo).ToList(),
            archivos.Where(a => a.Quitado).Select(MapArchivo).ToList(),
            TamanioMaximoMB,
            MaximoArchivos);
    }

    public async Task<ContratoArchivoDto> SubirFirmadoAsync(
        int usuarioId, int empresaId, int padronId, Stream contenido, string nombreOriginal, long tamanioBytes,
        int? ampliacionId, string? observacion, string? usuario, CancellationToken ct = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        _ = await _repo.ObtenerDatosContratoAsync(empresaId, padronId, ct)
            ?? throw new KeyNotFoundException($"Contrato {padronId} no encontrado.");

        if (ampliacionId is int id
            && (await _padronRepo.ListarAmpliacionesAsync(empresaId, padronId, id, ct)).Count == 0)
            throw new ArgumentException("Esa adenda no es de este contrato.");

        if (tamanioBytes <= 0)
            throw new ArgumentException("El archivo está vacío.");
        if (tamanioBytes > TamanioMaximoMB * 1024L * 1024L)
            throw new ArgumentException($"El archivo pesa más de {TamanioMaximoMB} MB. Escanéelo con menos resolución o en blanco y negro.");

        var obs = string.IsNullOrWhiteSpace(observacion) ? null : observacion.Trim();
        if (obs is { Length: > 200 })
            throw new ArgumentException("La nota es muy larga (como máximo 200 caracteres).");

        var vigentes = await _repo.ListarArchivosAsync(empresaId, padronId, incluirQuitados: false, ct);
        if (vigentes.Count >= MaximoArchivos)
            throw new ArgumentException($"El contrato ya tiene {MaximoArchivos} archivos firmados. Junte las hojas en un solo PDF o quite los que sobran.");

        // El tipo se decide por el contenido, no por el nombre ni por lo que diga el navegador.
        await using var copia = new MemoryStream();
        await contenido.CopyToAsync(copia, ct);
        var bytes = copia.ToArray();
        var (ext, tipo) = TipoPorContenido(bytes)
            ?? throw new ArgumentException("Solo se aceptan PDF o fotos JPG, PNG o WEBP.");

        var nombre = LimpiarNombre(nombreOriginal, ext);
        var relativa = $"contratos/{empresaId}/{padronId}/{Guid.NewGuid():N}.{ext}";
        var absoluta = Path.Combine(_basePath, relativa.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(absoluta)!);
        await File.WriteAllBytesAsync(absoluta, bytes, ct);

        int archivoId;
        try
        {
            archivoId = await _repo.CrearArchivoAsync(new ContratoArchivo
            {
                EmpresaId            = empresaId,
                PadronId             = padronId,
                ContratoAmpliacionId = ampliacionId,
                NombreOriginal       = nombre,
                ContentType          = tipo,
                TamanioBytes         = bytes.LongLength,
                RutaRelativa         = relativa,
                Observacion          = obs,
                Usuario              = usuario,
                UsuarioId            = usuarioId,
            }, ct);
        }
        catch
        {
            try { File.Delete(absoluta); } catch (IOException) { }
            throw;
        }

        var guardado = await _repo.ObtenerArchivoAsync(empresaId, padronId, archivoId, ct)
                       ?? throw new InvalidOperationException("El archivo se guardó pero no se pudo leer su registro.");
        return MapArchivo(guardado);
    }

    public async Task<(ContratoArchivoDto Archivo, Stream Contenido)?> AbrirFirmadoAsync(
        int usuarioId, int empresaId, int padronId, int archivoId, CancellationToken ct = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        var a = await _repo.ObtenerArchivoAsync(empresaId, padronId, archivoId, ct);
        if (a is null) return null;

        var absoluta = Path.GetFullPath(Path.Combine(_basePath, a.RutaRelativa.Replace('/', Path.DirectorySeparatorChar)));
        // La ruta la arma la API, pero nunca se sirve nada fuera de la carpeta de archivos.
        if (!absoluta.StartsWith(Path.GetFullPath(_basePath), StringComparison.OrdinalIgnoreCase) || !File.Exists(absoluta))
            return null;

        return (MapArchivo(a), File.OpenRead(absoluta));
    }

    public async Task<bool> QuitarFirmadoAsync(
        int usuarioId, int empresaId, int padronId, int archivoId, string? motivo, string? usuario, CancellationToken ct = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        var limpio = (motivo ?? string.Empty).Trim();
        if (limpio.Length < MotivoQuitarMinimo)
            throw new ArgumentException($"Escriba por qué se quita (al menos {MotivoQuitarMinimo} caracteres): queda registrado.");
        if (limpio.Length > MotivoQuitarMaximo)
            throw new ArgumentException($"El motivo es muy largo (como máximo {MotivoQuitarMaximo} caracteres).");

        // El archivo no se borra del disco: queda marcado como quitado, con quién, cuándo y por qué.
        return await _repo.QuitarArchivoAsync(empresaId, padronId, archivoId, usuario, limpio, ct);
    }

    public Task<IReadOnlyDictionary<int, int>> ContarFirmadosAsync(int empresaId, IReadOnlyCollection<int> padronIds, CancellationToken ct = default)
        => _repo.ContarArchivosAsync(empresaId, padronIds, ct);

    /// <summary>PDF, JPG, PNG o WEBP por su firma de bytes; null si no es ninguno.</summary>
    public static (string Ext, string ContentType)? TipoPorContenido(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 5 && b[0] == 0x25 && b[1] == 0x50 && b[2] == 0x44 && b[3] == 0x46 && b[4] == 0x2D) // %PDF-
            return ("pdf", "application/pdf");
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF)
            return ("jpg", "image/jpeg");
        if (b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47
            && b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A)
            return ("png", "image/png");
        if (b.Length >= 12 && b[0] == 0x52 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x46     // RIFF
            && b[8] == 0x57 && b[9] == 0x45 && b[10] == 0x42 && b[11] == 0x50)                  // WEBP
            return ("webp", "image/webp");
        return null;
    }

    /// <summary>El nombre con que se muestra y se baja: sin carpetas ni caracteres raros, con la extensión de lo que es.</summary>
    public static string LimpiarNombre(string? original, string ext)
    {
        var baseNombre = Path.GetFileNameWithoutExtension(Path.GetFileName((original ?? string.Empty).Replace('\\', '/')));
        var limpio = new string(baseNombre.Where(c => !char.IsControl(c) && !Path.GetInvalidFileNameChars().Contains(c) && c != '"').ToArray()).Trim();
        if (limpio.Length == 0) limpio = "contrato_firmado";
        if (limpio.Length > 120) limpio = limpio[..120];
        return $"{limpio}.{ext}";
    }

    private static ContratoArchivoDto MapArchivo(ContratoArchivo a) => new(
        a.Id, a.ContratoAmpliacionId, a.NumeroAdenda, a.NombreOriginal, a.ContentType, a.TamanioBytes, a.Observacion,
        a.Usuario, a.FechaRegistro, a.Quitado, a.QuitadoPor, a.QuitadoEl, a.MotivoQuitado);

    // ── helper: si no hay plantilla guardada devuelve la plantilla por defecto ───
    private async Task<PlantillaContrato> ObtenerODefaultAsync(int empresaId, CancellationToken ct)
    {
        var p = await _repo.ObtenerPlantillaAsync(empresaId, ct);
        return p ?? new PlantillaContrato { EmpresaId = empresaId, Clausulas = PlantillaDefault.Clausulas() };
    }
}
