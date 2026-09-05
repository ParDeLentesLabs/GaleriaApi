using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using Microsoft.Extensions.Logging;

namespace GaleriaApi.Application.Services;

public sealed class TipoCambioService : ITipoCambioService
{
    private readonly ITipoCambioRepository _repo;
    private readonly IExternalTipoCambioClient _externalClient;
    private readonly ILogger<TipoCambioService> _logger;

    public TipoCambioService(
        ITipoCambioRepository repo,
        IExternalTipoCambioClient externalClient,
        ILogger<TipoCambioService> logger)
    {
        _repo = repo;
        _externalClient = externalClient;
        _logger = logger;
    }

    public async Task<ApiResponse<TipoCambioDto>> ObtenerHoyAsync(CancellationToken ct = default)
    {
        var hoy = DateOnly.FromDateTime(DateTime.Now);
        var resultado = await SincronizarFechaAsync(hoy, ct);
        if (resultado.Success) return resultado;

        // SUNAT no publica sabados, domingos ni feriados: en esos dias rige el ultimo tipo de
        // cambio publicado. Devolverlo evita que toda la aplicacion muestre un error de carga.
        var ultimo = await _repo.ObtenerUltimoHastaAsync(hoy, ct);
        if (ultimo is null) return resultado;

        return ApiResponse<TipoCambioDto>.SuccessResponse(
            MapToDto(ultimo),
            $"Tipo de cambio del {ultimo.Fecha:dd/MM/yyyy} (ultimo publicado por SUNAT)");
    }

    public async Task<ApiResponse<TipoCambioDto>> SincronizarFechaAsync(DateOnly fecha, CancellationToken ct = default)
    {
        // Si ya existe en BD lo devolvemos directo
        var existente = await _repo.ObtenerPorFechaAsync(fecha, ct);
        if (existente is not null)
            return ApiResponse<TipoCambioDto>.SuccessResponse(MapToDto(existente), "Tipo de cambio obtenido desde base de datos");

        // Consultar API externa
        ExternalTcResult? tcExterno;
        try
        {
            tcExterno = await _externalClient.ObtenerAsync(fecha, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al consultar tipo de cambio externo para {Fecha}", fecha);
            return ApiResponse<TipoCambioDto>.ErrorResponse("No se pudo obtener el tipo de cambio de peruapi.com");
        }

        if (tcExterno is null)
            return ApiResponse<TipoCambioDto>.ErrorResponse($"peruapi.com no tiene datos para {fecha:yyyy-MM-dd} (puede ser fin de semana o feriado)");

        var entity = new TipoCambioSunat
        {
            Fecha = fecha,
            Compra = tcExterno.Compra,
            Venta = tcExterno.Venta,
            Moneda = tcExterno.Moneda,
            Fuente = tcExterno.Fuente,
            FechaRegistro = DateTime.UtcNow,
        };

        // Si dos requests llegan simultáneamente para la misma fecha sin datos,
        // el repositorio captura la violación de UNIQUE y devuelve false; seguimos leyendo BD.
        await _repo.InsertarAsync(entity, ct);

        var guardado = await _repo.ObtenerPorFechaAsync(fecha, ct) ?? entity;
        return ApiResponse<TipoCambioDto>.SuccessResponse(MapToDto(guardado), "Tipo de cambio sincronizado desde SUNAT");
    }

    public async Task<ApiResponse<TipoCambioPagedDto>> ListarAsync(
        int pagina, int porPagina,
        int? anio, int? mes,
        string? fechaDesde, string? fechaHasta,
        CancellationToken ct = default)
    {
        pagina = Math.Max(1, pagina);
        porPagina = Math.Clamp(porPagina, 5, 100);

        DateOnly? desde = null, hasta = null;
        if (!string.IsNullOrWhiteSpace(fechaDesde) && DateOnly.TryParse(fechaDesde, out var fd)) desde = fd;
        if (!string.IsNullOrWhiteSpace(fechaHasta) && DateOnly.TryParse(fechaHasta, out var fh)) hasta = fh;

        var (items, total) = await _repo.ListarPagedAsync(pagina, porPagina, anio, mes, desde, hasta, ct);

        var paged = new TipoCambioPagedDto
        {
            Items = items.Select(MapToDto).ToList(),
            Total = total,
            Pagina = pagina,
            PorPagina = porPagina,
        };

        return ApiResponse<TipoCambioPagedDto>.SuccessResponse(paged);
    }

    private static TipoCambioDto MapToDto(TipoCambioSunat e) => new()
    {
        TipoCambioId = e.TipoCambioId,
        Fecha = e.Fecha.ToString("yyyy-MM-dd"),
        Compra = e.Compra,
        Venta = e.Venta,
        Moneda = e.Moneda,
        Fuente = e.Fuente,
        FechaRegistro = e.FechaRegistro,
    };
}
