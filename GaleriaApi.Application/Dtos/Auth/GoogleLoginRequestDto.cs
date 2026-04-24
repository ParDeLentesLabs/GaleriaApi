using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos.Auth;

public sealed class GoogleLoginRequestDto
{
    [Required]
    public string Credential { get; set; } = string.Empty;
}