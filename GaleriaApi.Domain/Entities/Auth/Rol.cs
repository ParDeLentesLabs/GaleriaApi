namespace GaleriaApi.Domain.Entities.Auth;

public sealed class Rol
{
    public int RoleId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsSystemRole { get; set; }
}
