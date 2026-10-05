using System.Text.Json.Serialization;

namespace GaleriaApi.Application.Dtos.Auth;

/// <summary>Códigos de error que el controlador traduce a un estado HTTP.</summary>
public static class CodigosApiResponse
{
    /// <summary>Quien lo pide no tiene alcance sobre eso (otra galería, un SuperAdmin, él mismo): 403.</summary>
    public const string SinAlcance = "SIN_ALCANCE";
}

public sealed class ApiResponse<T>
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public T? Data { get; set; }
    public List<string>? Errors { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Codigo { get; set; }

    public static ApiResponse<T> SuccessResponse(T data, string message = "Operacion exitosa")
    {
        return new ApiResponse<T>
        {
            Success = true,
            Message = message,
            Data = data
        };
    }

    public static ApiResponse<T> ErrorResponse(string message, List<string>? errors = null)
    {
        return new ApiResponse<T>
        {
            Success = false,
            Message = message,
            Errors = errors
        };
    }

    /// <summary>El pedido es válido pero esa persona no tiene alcance para hacerlo.</summary>
    public static ApiResponse<T> SinAlcance(string message)
    {
        return new ApiResponse<T>
        {
            Success = false,
            Message = message,
            Codigo = CodigosApiResponse.SinAlcance
        };
    }
}
