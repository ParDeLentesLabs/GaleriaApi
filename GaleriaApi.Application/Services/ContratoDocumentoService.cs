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

    public ContratoDocumentoService(
        IContratoDocumentoRepository repo,
        IEmpresaRepository empresaRepo)
    {
        _repo        = repo;
        _empresaRepo = empresaRepo;
        // QuestPDF Community License (gratuita)
        QuestPDF.Settings.License = LicenseType.Community;
    }

    // ── generación WORD ──────────────────────────────────────────────────────────
    public async Task<byte[]> GenerarWordAsync(int usuarioId, int empresaId, int padronId, string? usuario, CancellationToken ct = default)
    {
        await _empresaRepo.UsuarioTieneAccesoAsync(usuarioId, empresaId); // valida acceso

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
        await _empresaRepo.UsuarioTieneAccesoAsync(usuarioId, empresaId);

        var datos     = await _repo.ObtenerDatosContratoAsync(empresaId, padronId, ct)
                        ?? throw new KeyNotFoundException($"Contrato {padronId} no encontrado.");
        var plantilla = await ObtenerODefaultAsync(empresaId, ct);
        var pdf       = PdfGenerator.Generar(datos, plantilla.Clausulas);

        await _repo.RegistrarDescargaAsync(empresaId, padronId, "PDF", usuario, ct);
        return pdf;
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
        var clausulas = dto.Clausulas
            .Select(c => new ClausulaContrato { Numero = c.Numero, Cuerpo = c.Cuerpo })
            .ToList();
        await _repo.GuardarPlantillaAsync(empresaId, clausulas, usuario, ct);
    }

    public async Task<List<ContratoDescargaDto>> ListarDescargasAsync(int usuarioId, int empresaId, int padronId, CancellationToken ct = default)
    {
        await _empresaRepo.UsuarioTieneAccesoAsync(usuarioId, empresaId);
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
