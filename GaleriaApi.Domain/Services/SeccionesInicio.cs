namespace GaleriaApi.Domain.Services;

/// <summary>
/// Qué partes del tablero de inicio ve cada usuario, según los módulos de su rol (el claim
/// «modulos» del token). Cada sección sale solo si el usuario puede abrir la pantalla que la
/// respalda: un cajero ve la caja y las deudas, no los impuestos ni el tipo de cambio.
/// </summary>
public static class SeccionesInicio
{
    public const int Padron = 13;
    public const int LecturaLuz = 18;
    public const int TipoCambio = 19;
    public const int DeudaAlquiler = 25;
    public const int Energia = 27;
    public const int GastosMantenimiento = 29;
    public const int Cobranzas = 30;
    public const int EgresoCaja = 31;
    public const int Impuestos = 42;
    public const int MovimientoCaja = 4013;
    public const int FechasVencimiento = 4017;
    public const int ImpuestoGenerar = 4020;
    public const int ImpuestoSunat = 4021;
    public const int Deudores = 4026;
    public const int Tiendas = 5013;

    public static bool Caja(IReadOnlySet<int> modulos, bool superAdmin) =>
        superAdmin || TieneAlguno(modulos, MovimientoCaja, Cobranzas, EgresoCaja);

    public static bool Deudas(IReadOnlySet<int> modulos, bool superAdmin) =>
        superAdmin || TieneAlguno(modulos, Deudores, Cobranzas);

    public static bool Contratos(IReadOnlySet<int> modulos, bool superAdmin) =>
        superAdmin || TieneAlguno(modulos, Padron, FechasVencimiento, Tiendas);

    public static bool AlquilerDelMes(IReadOnlySet<int> modulos, bool superAdmin) =>
        superAdmin || TieneAlguno(modulos, DeudaAlquiler);

    public static bool EnergiaDelMes(IReadOnlySet<int> modulos, bool superAdmin) =>
        superAdmin || TieneAlguno(modulos, Energia);

    public static bool MantenimientoDelMes(IReadOnlySet<int> modulos, bool superAdmin) =>
        superAdmin || TieneAlguno(modulos, GastosMantenimiento);

    public static bool TipoCambioDelDia(IReadOnlySet<int> modulos, bool superAdmin) =>
        superAdmin || TieneAlguno(modulos, TipoCambio);

    public static bool ImpuestoDelMes(IReadOnlySet<int> modulos, bool superAdmin) =>
        superAdmin || TieneAlguno(modulos, ImpuestoGenerar, ImpuestoSunat);

    /// <summary>Los módulos del claim «modulos» (ids separados por comas).</summary>
    public static IReadOnlySet<int> Leer(string? claim) =>
        (claim ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => int.TryParse(x, out var id) ? id : 0)
            .Where(id => id > 0)
            .ToHashSet();

    private static bool TieneAlguno(IReadOnlySet<int> modulos, params int[] ids) => ids.Any(modulos.Contains);
}
