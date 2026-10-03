using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace GaleriaApi.Application.Services;

public sealed class ContratoDocumentoService : IContratoDocumentoService
{
    private readonly IContratoDocumentoRepository _repo;
    private readonly IEmpresaRepository _empresaRepo;
    private readonly IPadronRepository _padronRepo;

    public ContratoDocumentoService(
        IContratoDocumentoRepository repo,
        IEmpresaRepository empresaRepo,
        IPadronRepository padronRepo)
    {
        _repo        = repo;
        _empresaRepo = empresaRepo;
        _padronRepo  = padronRepo;
        // QuestPDF Community License (gratuita)
        QuestPDF.Settings.License = LicenseType.Community;
    }

    // ── generación WORD ──────────────────────────────────────────────────────────
    public async Task<byte[]> GenerarWordAsync(int usuarioId, int empresaId, int padronId, string? usuario, CancellationToken ct = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);

        var datos     = await _repo.ObtenerDatosContratoAsync(empresaId, padronId, ct)
                        ?? throw new KeyNotFoundException($"Contrato {padronId} no encontrado.");
        var plantilla = await ObtenerODefaultAsync(empresaId, ct);
        var docx      = WordGenerator.Generar(datos, plantilla.Clausulas);

        await _repo.RegistrarDescargaAsync(empresaId, padronId, "WORD", usuario, ct);
        return docx;
    }

    // ── generación PDF ───────────────────────────────────────────────────────────
    public async Task<byte[]> GenerarPdfAsync(int usuarioId, int empresaId, int padronId, string? usuario, CancellationToken ct = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);

        var datos     = await _repo.ObtenerDatosContratoAsync(empresaId, padronId, ct)
                        ?? throw new KeyNotFoundException($"Contrato {padronId} no encontrado.");
        var plantilla = await ObtenerODefaultAsync(empresaId, ct);
        var pdf       = PdfGenerator.Generar(datos, plantilla.Clausulas);

        await _repo.RegistrarDescargaAsync(empresaId, padronId, "PDF", usuario, ct);
        return pdf;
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

    // ── plantilla ────────────────────────────────────────────────────────────────
    public async Task<PlantillaContratoDto> ObtenerPlantillaAsync(int empresaId, CancellationToken ct = default)
    {
        var p = await ObtenerODefaultAsync(empresaId, ct);
        return new PlantillaContratoDto(
            p.Clausulas.Select(c => new ClausulaDto(c.Numero, c.Cuerpo)).ToList(),
            p.FechaModificacion == default ? null : p.FechaModificacion,
            p.ModificadoPor);
    }

    public async Task GuardarPlantillaAsync(int empresaId, GuardarPlantillaDto dto, string? usuario, CancellationToken ct = default)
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
        await _repo.GuardarPlantillaAsync(empresaId, clausulas, usuario, ct);
    }

    public async Task<List<ContratoDescargaDto>> ListarDescargasAsync(int usuarioId, int empresaId, int padronId, CancellationToken ct = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        var list = await _repo.ListarDescargasAsync(empresaId, padronId, ct);
        return list.Select(d => new ContratoDescargaDto(d.Id, d.TipoArchivo, d.FechaDescarga, d.Usuario)).ToList();
    }

    // ── helper: si no hay plantilla guardada devuelve la plantilla por defecto ───
    private async Task<PlantillaContrato> ObtenerODefaultAsync(int empresaId, CancellationToken ct)
    {
        var p = await _repo.ObtenerPlantillaAsync(empresaId, ct);
        return p ?? new PlantillaContrato { EmpresaId = empresaId, Clausulas = PlantillaDefault.Clausulas() };
    }
}
