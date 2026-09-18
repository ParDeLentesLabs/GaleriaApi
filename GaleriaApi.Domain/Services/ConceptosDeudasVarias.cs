namespace GaleriaApi.Domain.Services;

/// <summary>
/// Qué conceptos se generan en Deudas Varias. FoxPro (e_agua.scx) ofrecía todos los de cobro
/// (PLAN_5 con TC="E") y grababa el cargo con el grupo del concepto, así que Cobranzas lo cobraba
/// con ese grupo. En la web varios de esos conceptos tienen pantalla propia, que controla si el
/// mes ya está generado solo con su código: generarlos aquí también cobraba dos veces o hacía que
/// esa pantalla diera el mes por generado. Y la deuda varia se cobra con el mantenimiento: la
/// cobranza de alquiler solo conoce las cuotas del contrato.
/// </summary>
public static class ConceptosDeudasVarias
{
    /// <summary>Motivo por el que el concepto no se genera aquí; <c>null</c> si se puede.</summary>
    public static string? MotivoExclusion(string? codigo, string? grupo, string? tc, bool activo)
    {
        if (!activo) return "Está inactivo.";
        if (!string.Equals(tc?.Trim(), "E", StringComparison.OrdinalIgnoreCase))
            return "Es un concepto de egreso.";

        var cod = (codigo ?? string.Empty).Trim().ToUpperInvariant();
        var grp = (grupo ?? string.Empty).Trim().ToUpperInvariant();

        if (grp == "ALQUILER")
            return "Es del alquiler: las cuotas del contrato se generan en Deuda de Alquiler.";
        if (cod is "E003" or "AR")
            return "Los arbitrios los paga la administración: no se cargan al inquilino.";
        if (cod is "E004" or "LUZ")
            return "La energía se genera en Deudas de Energía Eléctrica.";
        if (cod is "E002" or "AGUA")
            return "El agua se genera en Deuda Agua.";
        if (cod is "E006" or "VA002")
            return "El mantenimiento se genera en Gastos de Mantenimiento.";
        if (grp != "MANTENIMIENTO")
            return "Solo se cobran los conceptos del grupo MANTENIMIENTO (se cobran con el mantenimiento).";

        return null;
    }
}
