namespace GaleriaApi.Application.Dtos;

public sealed class PisoDto
{
    public int Id { get; init; }
    public string Nombre { get; init; } = string.Empty;
    public int Numero { get; init; }
    public string? Descripcion { get; init; }
    public bool Activo { get; init; }
    public bool EsSotano { get; init; }
    public int? TipoSotanoId { get; init; }
    public int EmpresaId { get; init; }
    public DateTime FechaCreacion { get; init; }
    public DateTime? FechaModificacion { get; init; }

    /// <summary>Versión de la fila al leerla (S-32): se devuelve al guardar para no pisar el cambio de otra persona.</summary>
    public long? Version { get; init; }
}
