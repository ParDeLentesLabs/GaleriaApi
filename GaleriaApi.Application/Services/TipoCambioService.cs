using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;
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

    /// <summary>
    /// Fechas que el servicio externo no pudo dar hace poco. Sin esto, en un sábado, domingo o feriado (o con el
    /// servicio caído) cada pantalla esperaba de 1 a 6 s la misma respuesta negativa (B-16 del CODIGO 123).
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<DateOnly, DateTime> FallosRecientes = new();
    private static readonly TimeSpan EsperaTrasFallo = TimeSpan.FromMinutes(15);

    public async Task<ApiResponse<TipoCambioDto>> ObtenerHoyAsync(CancellationToken ct = default)
    {
        // El día de Lima, no el del servidor (UTC): de 7 p. m. a medianoche el servidor ya está en el día siguiente.
        var hoy = DateOnly.FromDateTime(HoraPeru.Hoy());
        var resultado = await SincronizarAsync(hoy, recordarFallos: true, ct);
        if (resultado.Success) return resultado;

        // SUNAT no publica sabados, domingos ni feriados: en esos dias rige el ultimo tipo de
        // cambio publicado. Devolverlo evita que toda la aplicacion muestre un error de carga.
        var ultimo = await _repo.ObtenerUltimoHastaAsync(hoy, ct);
        if (ultimo is null) return resultado;

        return ApiResponse<TipoCambioDto>.SuccessResponse(
            MapToDto(ultimo),
            $"Tipo de cambio del {ultimo.Fecha:dd/MM/yyyy} (ultimo publicado por SUNAT)");
    }

    /// <summary>
    /// Alta o corrección a mano. Hace falta cuando SUNAT no publicó todavía (feriados, caída de
    /// la API) o cuando el valor cargado está mal: en FoxPro el tipo de cambio se escribía así.
    /// </summary>
    public async Task<ApiResponse<TipoCambioDto>> GuardarManualAsync(
        TipoCambioManualDto dto, string usuario, CancellationToken ct = default)
    {
        if (!DateOnly.TryParse(dto.Fecha, out var fecha))
            return ApiResponse<TipoCambioDto>.ErrorResponse("Formato de fecha inválido. Use yyyy-MM-dd");
        if (fecha.Year < 2000 || fecha > DateOnly.FromDateTime(DateTime.Today).AddDays(31))
            return ApiResponse<TipoCambioDto>.ErrorResponse("La fecha no es válida.");
        // Los mismos topes que el tipo de cambio del día: 0,001 pasaba (B-07 del CODIGO 123).
        if (dto.Compra < ReglasTipoCambioDia.Minimo || dto.Venta < ReglasTipoCambioDia.Minimo
            || dto.Compra > ReglasTipoCambioDia.Maximo || dto.Venta > ReglasTipoCambioDia.Maximo)
            return ApiResponse<TipoCambioDto>.ErrorResponse(
                $"La compra y la venta deben estar entre {ReglasTipoCambioDia.Minimo:0.##} y {ReglasTipoCambioDia.Maximo:0.##} soles por dólar.");
        if (dto.Venta < dto.Compra)
            return ApiResponse<TipoCambioDto>.ErrorResponse("La venta no puede ser menor que la compra.");

        var entidad = new TipoCambioSunat
        {
            Fecha = fecha,
            Compra = decimal.Round(dto.Compra, 4),
            Venta = decimal.Round(dto.Venta, 4),
            Moneda = "USD",
            Fuente = string.IsNullOrWhiteSpace(usuario) ? "MANUAL" : $"MANUAL:{usuario}",
            FechaRegistro = DateTime.UtcNow,
        };

        var id = await _repo.GuardarAsync(entidad, ct);
        _logger.LogInformation("Tipo de cambio {Fecha} grabado a mano por {Usuario}", fecha, usuario);
        var guardado = await _repo.ObtenerPorFechaAsync(fecha, ct) ?? entidad;
        return ApiResponse<TipoCambioDto>.SuccessResponse(
            MapToDto(guardado), id > 0 ? "Tipo de cambio guardado" : "Tipo de cambio guardado");
    }

    public async Task<ApiResponse<bool>> EliminarAsync(DateOnly fecha, CancellationToken ct = default)
    {
        var borrado = await _repo.EliminarAsync(fecha, ct);
        return borrado
            ? ApiResponse<bool>.SuccessResponse(true, "Tipo de cambio eliminado")
            : ApiResponse<bool>.ErrorResponse("No hay tipo de cambio registrado para esa fecha.");
    }

    /// <summary>Pedido explícito (botón «actualizar», tarea programada): siempre consulta el servicio externo.</summary>
    public Task<ApiResponse<TipoCambioDto>> SincronizarFechaAsync(DateOnly fecha, CancellationToken ct = default)
        => SincronizarAsync(fecha, recordarFallos: false, ct);

    private async Task<ApiResponse<TipoCambioDto>> SincronizarAsync(DateOnly fecha, bool recordarFallos, CancellationToken ct)
    {
        // Si ya existe en BD lo devolvemos directo
        var existente = await _repo.ObtenerPorFechaAsync(fecha, ct);
        if (existente is not null)
            return ApiResponse<TipoCambioDto>.SuccessResponse(MapToDto(existente), "Tipo de cambio obtenido desde base de datos");

        if (recordarFallos && FallosRecientes.TryGetValue(fecha, out var fallo) && DateTime.UtcNow - fallo < EsperaTrasFallo)
            return ApiResponse<TipoCambioDto>.ErrorResponse($"peruapi.com no tiene datos para {fecha:yyyy-MM-dd} (puede ser fin de semana o feriado)");

        // Consultar API externa
        ExternalTcResult? tcExterno;
        try
        {
            tcExterno = await _externalClient.ObtenerAsync(fecha, ct);
        }
        catch (Exception ex)
        {
            FallosRecientes[fecha] = DateTime.UtcNow;
            _logger.LogError(ex, "Error al consultar tipo de cambio externo para {Fecha}", fecha);
            return ApiResponse<TipoCambioDto>.ErrorResponse("No se pudo obtener el tipo de cambio de peruapi.com");
        }

        if (tcExterno is null)
        {
            FallosRecientes[fecha] = DateTime.UtcNow;
            return ApiResponse<TipoCambioDto>.ErrorResponse($"peruapi.com no tiene datos para {fecha:yyyy-MM-dd} (puede ser fin de semana o feriado)");
        }

        FallosRecientes.TryRemove(fecha, out _);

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
