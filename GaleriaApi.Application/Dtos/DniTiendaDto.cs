namespace GaleriaApi.Application.Dtos;

public sealed class DniTiendaDto
{
    public string Dni { get; init; } = string.Empty;
    public string? Nombre { get; init; }
    public bool EsPrincipal { get; init; }
}
