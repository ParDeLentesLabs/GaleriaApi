namespace GaleriaApi.Application.Dtos.Auth;

public sealed class RolAccesoDto
{
    public int RoleId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsSystemRole { get; set; }

    /// <summary>Un rol archivado no se ofrece al asignar; quien lo tiene lo conserva.</summary>
    public bool Activo { get; set; } = true;

    /// <summary>El rol consulta pero no escribe.</summary>
    public bool SoloLectura { get; set; }
}
