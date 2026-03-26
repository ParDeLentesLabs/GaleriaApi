namespace GaleriaApi.Application.Dtos.Auth;

public sealed class RolAccesoDto
{
    public int RoleId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsSystemRole { get; set; }
}
