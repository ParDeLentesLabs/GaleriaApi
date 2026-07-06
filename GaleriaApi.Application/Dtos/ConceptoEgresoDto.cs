namespace GaleriaApi.Application.Dtos;

public sealed class ConceptoEgresoDto
{
    public int Id { get; init; }
    public string Codigo { get; init; } = string.Empty;
    public string Cuenta { get; init; } = string.Empty;
    public string Descripcion { get; init; } = string.Empty;
    public string Grupo { get; init; } = string.Empty;
    public string Tc { get; init; } = "S";
    public bool Activo { get; init; }
}

public sealed class SaveConceptoEgresoDto
{
    public string Codigo { get; init; } = string.Empty;
    public string Cuenta { get; init; } = string.Empty;
    public string Descripcion { get; init; } = string.Empty;
    public string Grupo { get; init; } = "ALQUILER";
    public string Tc { get; init; } = "S";
    public bool Activo { get; init; } = true;
}
