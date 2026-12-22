namespace GaleriaApi.Domain.Services;

/// <summary>
/// Hasta dónde llega un administrador de galería (S-29 y S-30 de la auditoría del 09/12/2026). El rol de una persona vale
/// en todas sus galerías, así que cambiarle la clave, el rol, el estado o las galerías es cambiarla también en las otras.
/// Por eso un AdminGaleria solo administra a quien trabaja únicamente en galerías suyas; si la persona tiene además otra
/// galería (o ninguna), la administra el SuperAdmin, que es el único con alcance sobre todas.
/// </summary>
public static class ReglasAlcanceGalerias
{
    public const string MensajeElegirGaleria =
        "Esa persona trabaja en varias galerías: entre a la galería donde quiere cambiarle el rol y hágalo desde ahí.";

    public const string MensajeOtraGaleria =
        "Esa persona también trabaja en otra galería: sus accesos los cambia un SuperAdmin.";

    public const string MensajeSinGaleriaPropia = "Ese usuario no pertenece a ninguna de sus galerías.";

    /// <summary>Los roles que administran una galería: AdminGaleria y SuperAdmin.</summary>
    public static bool EsRolQueAdministra(string? nombreDelRol)
        => string.Equals(nombreDelRol?.Trim(), "AdminGaleria", StringComparison.OrdinalIgnoreCase)
           || ReglasSuperAdmin.EsElRolSuperAdmin(nombreDelRol);

    /// <summary>true si todas las galerías de la persona son del administrador (y tiene al menos una).</summary>
    public static bool PuedeAdministrar(IReadOnlyCollection<int> galeriasDelAdministrador, IReadOnlyCollection<int> galeriasDeLaPersona)
        => galeriasDeLaPersona.Count > 0 && galeriasDeLaPersona.All(galeriasDelAdministrador.Contains);

    /// <summary>null si puede; si no, el motivo para mostrar.</summary>
    public static string? Motivo(IReadOnlyCollection<int> galeriasDelAdministrador, IReadOnlyCollection<int> galeriasDeLaPersona)
    {
        if (PuedeAdministrar(galeriasDelAdministrador, galeriasDeLaPersona)) return null;
        return galeriasDeLaPersona.Any(galeriasDelAdministrador.Contains) ? MensajeOtraGaleria : MensajeSinGaleriaPropia;
    }
}
