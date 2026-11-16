namespace GaleriaApi.Application.Dtos.Auth;

public sealed class AvisoSeguridadDto
{
    public int AvisoSeguridadId { get; init; }
    public string Tipo { get; init; } = string.Empty;
    public int? UsuarioId { get; init; }
    public string Titulo { get; init; } = string.Empty;
    public string? Detalle { get; init; }
    public DateTime FechaUtc { get; init; }
}

public sealed class SesionActivaDto
{
    public Guid SesionId { get; init; }
    public int UsuarioId { get; init; }
    public string Email { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public string? Galeria { get; init; }
    public DateTime InicioUtc { get; init; }
    public DateTime UltimaActividadUtc { get; init; }
    public DateTime ExpiraEnUtc { get; init; }
    public string? Ip { get; init; }
    public string? Navegador { get; init; }
}

/// <summary>Lo que responde el latido: cuánto le queda a la sesión.</summary>
public sealed class LatidoDto
{
    public DateTime ExpiraEn { get; init; }
    public int InactividadMinutos { get; init; }
}
