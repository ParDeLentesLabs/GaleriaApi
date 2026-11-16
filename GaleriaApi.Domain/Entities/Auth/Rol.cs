namespace GaleriaApi.Domain.Entities.Auth;

public sealed class Rol
{
    public int RoleId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsSystemRole { get; set; }

    /// <summary>El rol consulta pero no escribe. Lo hace cumplir el backend, no la interfaz.</summary>
    public bool SoloLectura { get; set; }

    /// <summary>Un rol archivado ya no se puede asignar; quien lo tiene lo conserva.</summary>
    public bool Activo { get; set; } = true;
}
