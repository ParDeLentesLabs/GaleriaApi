namespace GaleriaApi.Application.Dtos;

public sealed class TiendaDto
{
    public int Id { get; init; }
    public string NombreComercial { get; init; } = string.Empty;
    public bool Activa { get; init; }
}
