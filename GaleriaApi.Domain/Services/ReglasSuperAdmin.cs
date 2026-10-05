namespace GaleriaApi.Domain.Services;

/// <summary>
/// Quién puede ser SuperAdmin (F-03 del registro): como mucho tres cuentas, y si la configuración trae una lista de
/// correos autorizados (<c>Seguridad:SuperAdminsPermitidos</c>), solo esos. Los administradores de galería (AdminGaleria)
/// manejan a los usuarios de sus galerías pero no crean SuperAdmin ni lo son.
/// </summary>
public static class ReglasSuperAdmin
{
    public const string NombreDelRol = "SuperAdmin";
    public const int Maximo = 3;

    public static bool EsElRolSuperAdmin(string? nombreDelRol)
        => string.Equals(nombreDelRol?.Trim(), NombreDelRol, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Si a esa cuenta se le puede dar el rol SuperAdmin. <paramref name="yaTieneElRol"/>: quien ya lo tiene no suma uno más.
    /// </summary>
    public static string? MotivoParaNoDarElRol(
        string? correo, bool yaTieneElRol, int superAdminsActuales, IReadOnlyCollection<string>? correosPermitidos)
    {
        if (yaTieneElRol) return null;

        if (correosPermitidos is { Count: > 0 }
            && !correosPermitidos.Contains(correo?.Trim() ?? string.Empty, StringComparer.OrdinalIgnoreCase))
        {
            return "Ese correo no está en la lista de SuperAdmin autorizados del servidor. Solo quienes figuran ahí pueden serlo.";
        }

        if (superAdminsActuales >= Maximo)
        {
            return $"Ya hay {Maximo} SuperAdmin, que es el máximo. Hay que dar de baja a uno antes de agregar otro.";
        }

        return null;
    }
}
