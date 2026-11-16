namespace GaleriaApi.Application.Dtos;

public sealed class ConstanteDto
{
    public int ConstanteId { get; init; }
    public string Clave { get; init; } = string.Empty;
    public string Valor { get; init; } = string.Empty;
    public string Descripcion { get; init; } = string.Empty;
    public string Grupo { get; init; } = string.Empty;
    public DateTime FechaModificacion { get; init; }
}

public sealed class ActualizarConstanteDto
{
    public string Valor { get; init; } = string.Empty;
}

public sealed class CrearConstanteDto
{
    public string Clave { get; init; } = string.Empty;
    public string Valor { get; init; } = string.Empty;
    public string Descripcion { get; init; } = string.Empty;
    public string Grupo { get; init; } = "GENERAL";
}
