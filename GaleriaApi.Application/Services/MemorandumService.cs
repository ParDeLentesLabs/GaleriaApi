using System.Globalization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;

namespace GaleriaApi.Application.Services;

public sealed class MemorandumService : IMemorandumService
{
    private readonly IMemorandumRepository _memorandumRepository;
    private readonly IEmpresaRepository _empresaRepository;

    public MemorandumService(IMemorandumRepository memorandumRepository, IEmpresaRepository empresaRepository)
    {
        _memorandumRepository = memorandumRepository;
        _empresaRepository = empresaRepository;
    }

    public async Task<int> ObtenerSiguienteNumeroAsync(int usuarioId, int empresaId, int anio, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        return await _memorandumRepository.ObtenerSiguienteNumeroAsync(empresaId, anio, cancellationToken);
    }

    public async Task<MemorandumPreviewResponseDto> ObtenerPreviewAsync(int usuarioId, int empresaId, MemorandumPreviewRequestDto request, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var fecha = ParseFecha(request.Fecha) ?? DateTime.Today;
        var numeroMemo = string.IsNullOrWhiteSpace(request.NumeroMemorandum)
            ? "S/N"
            : request.NumeroMemorandum.Trim();

        var items = await _memorandumRepository.ListarPreviewAsync(
            empresaId,
            request.R3Desde,
            request.R3Hasta,
            soloEstadoSaldo: true,
            request.AgruparSaldosVencidos,
            cancellationToken);

        var usaFiltroRelajado = false;
        if (items.Count == 0)
        {
            // Fallback: keep FoxPro R3/Periodo criteria but relax Estado to return real rows.
            items = await _memorandumRepository.ListarPreviewAsync(
                empresaId,
                request.R3Desde,
                request.R3Hasta,
                soloEstadoSaldo: false,
                request.AgruparSaldosVencidos,
                cancellationToken);
            usaFiltroRelajado = true;
        }

        return new MemorandumPreviewResponseDto
        {
            Fecha = fecha.ToString("dd/MM/yyyy"),
            NumeroMemorandum = numeroMemo,
            AgruparSaldosVencidos = request.AgruparSaldosVencidos,
            IncluirEstadoCuenta = request.IncluirEstadoCuenta,
            UsaFiltroRelajado = usaFiltroRelajado,
            Nota = request.Nota,
            Items = items.Select(Map).ToList()
        };
    }

    private static DateTime? ParseFecha(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var raw = value.Trim();
        if (DateTime.TryParseExact(raw, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return parsed;
        }

        if (DateTime.TryParse(raw, out parsed))
        {
            return parsed;
        }

        return null;
    }

    private async Task ValidarAccesoEmpresaAsync(int usuarioId, int empresaId)
    {
        var tieneAcceso = await _empresaRepository.UsuarioTieneAccesoAsync(usuarioId, empresaId);
        if (!tieneAcceso)
        {
            throw new UnauthorizedAccessException("Usuario sin acceso a la galeria seleccionada.");
        }
    }

    private static MemorandumPreviewItemDto Map(MemorandumPreviewItem item)
    {
        return new MemorandumPreviewItemDto
        {
            Tienda = item.Tienda,
            Reg = item.Reg,
            Nombre = item.Nombre,
            Mensual = item.Mensual,
            FechaInicio = item.FechaInicio,
            FechaFin = item.FechaFin,
            Meses = item.Meses,
            TotalSoles = item.TotalSoles,
            TotalDolares = item.TotalDolares,
            ACuenta = item.ACuenta,
            SaldoSoles = item.SaldoSoles,
            SaldoDolares = item.SaldoDolares,
            Estado = item.Estado,
            R1 = item.R1,
            R2 = item.R2,
            R3 = item.R3,
            Periodo = item.Periodo,
            R3Soles = item.R3Soles,
            R3Dolares = item.R3Dolares,
            Deuda = item.Deuda,
            Xxffinal = item.Xxffinal
        };
    }
}
