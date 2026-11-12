namespace GaleriaApi.Application.Dtos.Auth;

/// <summary>
/// Lo que el SuperAdmin puede cambiar de una galería: dirección y teléfono de contacto (la foto va aparte). No lleva nombre,
/// razón social, RUC ni estado a propósito: aunque alguien los mande, no se leen.
/// </summary>
public sealed class ActualizarGaleriaRequestDto
{
    public string? Direccion { get; set; }
    public string? Telefono { get; set; }
}
