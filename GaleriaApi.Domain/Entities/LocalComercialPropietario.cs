namespace GaleriaApi.Domain.Entities;

public sealed class LocalComercialPropietario
{
    public int PropietarioId { get; init; }
    public int TiendaId { get; init; }
    public string? TipoPersona { get; init; }
    public string? RazonSocial { get; init; }
    public string? Ruc { get; init; }
    public string? Dni { get; init; }
    public string? RepresentanteLegal { get; init; }
    public string? Telefono { get; init; }
    public string? Celular { get; init; }
    public string? Direccion { get; init; }
    public int Orden { get; init; }
    public DateTime FechaCreacion { get; init; }
}
