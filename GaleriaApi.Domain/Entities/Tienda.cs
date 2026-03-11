namespace GaleriaApi.Domain.Entities;

public sealed class Tienda
{
    public int Id { get; init; }
    public string NombreComercial { get; init; } = string.Empty;
    public bool Activa { get; init; }
}
