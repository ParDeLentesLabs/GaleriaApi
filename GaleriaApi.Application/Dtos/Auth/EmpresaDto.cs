namespace GaleriaApi.Application.Dtos.Auth;

public sealed class EmpresaDto
{
    public int EmpresaId { get; set; }
    public string RazonSocial { get; set; } = string.Empty;
    public string? NombreComercial { get; set; }
    public string? Ruc { get; set; }
    public string? Direccion { get; set; }
    public string? Telefono { get; set; }
    public string? Email { get; set; }
    public string? Logo { get; set; }

    /// <summary>Al listar las galerías de una persona: los roles que tiene en esta (S-30).</summary>
    public List<string>? RolesDeLaPersona { get; set; }
}
