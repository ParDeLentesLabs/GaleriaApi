using System.Text.Json.Serialization;

namespace GaleriaApi.Application.Dtos.Auth;

public sealed class LoginResponseDto
{
    public bool Success { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Token { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Email { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ImagenPerfil { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? TokenExpiration { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<EmpresaDto>? EmpresasDisponibles { get; set; }

    /// <summary>Por qué no se pudo ingresar, cuando hay algo útil que decirle a la persona (bloqueo, intentos que quedan).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Message { get; set; }

    /// <summary>BLOQUEO_TEMPORAL o CUENTA_BLOQUEADA, para que la pantalla distinga el caso.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Codigo { get; set; }

    /// <summary>Hasta cuándo dura la sesión, pase lo que pase (límite absoluto).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? SesionExpiraEn { get; set; }

    /// <summary>Minutos sin usar el sistema tras los cuales la sesión se cierra sola.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? InactividadMinutos { get; set; }
}
