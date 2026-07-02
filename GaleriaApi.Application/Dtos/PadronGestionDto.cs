namespace GaleriaApi.Application.Dtos;

public sealed class PadronGestionItemDto
{
    public int PadronId { get; init; }
    public string Puesto { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public string Situacion { get; init; } = string.Empty;
    public string PisoNombre { get; init; } = string.Empty;
    public int PisoOrden { get; init; }
}

public sealed class PadronSituacionUpdateDto
{
    public string Situacion { get; init; } = string.Empty;
}

public sealed class PadronPagoMensualDto
{
    public decimal? PagoMensual { get; init; }
    public string? Moneda { get; init; }
}
