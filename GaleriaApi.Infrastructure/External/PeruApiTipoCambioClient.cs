using System.Text.Json;
using System.Text.Json.Serialization;
using GaleriaApi.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace GaleriaApi.Infrastructure.External;

/// <summary>
/// Implementación del cliente HTTP para peruapi.com.
/// Documentación: https://peruapi.com — endpoint GET /api/tipo_cambio?fecha=yyyy-MM-dd&api_token=TOKEN
/// </summary>
public sealed class PeruApiTipoCambioClient : IExternalTipoCambioClient
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly string _baseUrl;
    private readonly string _endpoint;
    private readonly string _apiToken;
    private readonly ILogger<PeruApiTipoCambioClient> _logger;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public PeruApiTipoCambioClient(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<PeruApiTipoCambioClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _baseUrl = configuration["PeruApi:BaseUrl"] ?? "https://peruapi.com";
        _endpoint = configuration["PeruApi:TipoCambioEndpoint"] ?? "/api/tipo_cambio";
        _apiToken = configuration["PeruApi:ApiToken"] ?? string.Empty;
        _logger = logger;
    }

    public async Task<ExternalTcResult?> ObtenerAsync(DateOnly fecha, CancellationToken ct = default)
    {
        var url = $"{_baseUrl}{_endpoint}?fecha={fecha:yyyy-MM-dd}&api_token={_apiToken}";

        var client = _httpClientFactory.CreateClient("PeruApi");
        HttpResponseMessage response;

        try
        {
            response = await client.GetAsync(url, ct);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Error de red al consultar peruapi.com para {Fecha}", fecha);
            throw;
        }

        if (!response.IsSuccessStatusCode)
        {
            // El motivo viene en el cuerpo y es lo que hay que arreglar: «Token inválido o ausente»
            // (falta la clave en el despliegue) no se resuelve igual que «IP … no autorizada para
            // este token» (se autoriza la IP del servidor en la cuenta de peruapi.com).
            string? motivo = null;
            try
            {
                var cuerpo = await response.Content.ReadAsStringAsync(ct);
                motivo = JsonSerializer.Deserialize<PeruApiResponse>(cuerpo, JsonOpts)?.Mensaje;
            }
            catch (JsonException)
            {
                // Sin cuerpo legible queda el código HTTP.
            }

            _logger.LogWarning("peruapi.com devolvió HTTP {Status} para {Fecha}: {Motivo}",
                (int)response.StatusCode, fecha, motivo ?? "(sin detalle)");
            return null;
        }

        var json = await response.Content.ReadAsStringAsync(ct);
        PeruApiResponse? parsed;

        try
        {
            parsed = JsonSerializer.Deserialize<PeruApiResponse>(json, JsonOpts);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "No se pudo deserializar respuesta de peruapi.com para {Fecha}: {Json}", fecha, json);
            return null;
        }

        if (parsed is null || parsed.Code != "200" || parsed.Compra == 0 || parsed.Venta == 0)
        {
            _logger.LogInformation("peruapi.com sin datos válidos para {Fecha}. Mensaje: {Msg}", fecha, parsed?.Mensaje);
            return null;
        }

        return new ExternalTcResult(
            Compra: parsed.Compra,
            Venta: parsed.Venta,
            Moneda: parsed.Moneda ?? "USD",
            Fuente: parsed.Fuente ?? "SUNAT"
        );
    }

    private sealed class PeruApiResponse
    {
        [JsonPropertyName("fecha")]   public string? Fecha   { get; init; }
        [JsonPropertyName("compra")]  public decimal Compra  { get; init; }
        [JsonPropertyName("venta")]   public decimal Venta   { get; init; }
        [JsonPropertyName("moneda")]  public string? Moneda  { get; init; }
        [JsonPropertyName("fuente")]  public string? Fuente  { get; init; }
        [JsonPropertyName("code")]    public string? Code    { get; init; }
        [JsonPropertyName("mensaje")] public string? Mensaje { get; init; }
    }
}
