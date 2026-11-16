namespace GaleriaApi.Domain.Interfaces.Repositories.Auth;

/// <summary>
/// Lo único que se cambia de una galería desde el sistema: su dirección, su teléfono de contacto, su foto y su lugar en las
/// listas. El nombre, la
/// razón social, el RUC y el estado no se tocan (solo por base de datos).
/// </summary>
public interface IGaleriaDatosRepository
{
    /// <summary>Cambia dirección y teléfono de una galería activa; false si no existe o está inactiva.</summary>
    Task<bool> ActualizarContactoAsync(int empresaId, string direccion, string? telefono);

    /// <summary>Cambia la foto (ruta del archivo dentro de la carpeta de archivos, o null para volver a la genérica).</summary>
    Task<bool> ActualizarLogoAsync(int empresaId, string? logo);

    /// <summary>Guarda el orden de las galerías activas: la primera de la lista queda con Orden = 1. Todo o nada.</summary>
    Task<bool> GuardarOrdenAsync(IReadOnlyList<int> empresaIdsEnOrden);
}
