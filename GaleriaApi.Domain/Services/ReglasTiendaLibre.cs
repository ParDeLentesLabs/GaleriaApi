namespace GaleriaApi.Domain.Services;

/// <summary>
/// Cuándo una fila del padrón es una «tienda libre» (sin contrato) y no un contrato (B-65 del CODIGO 123).
/// <para>
/// <c>Padron.Libre</c> viene de FoxPro: «S» marca la fila de una tienda vacía. Antes, el tablero, Impuestos, Energía y
/// Gastos de Mantenimiento tomaban como libre cualquier valor no vacío, y la pantalla guardaba los contratos nuevos con
/// «S» (copiado del catálogo) o «N» (al modificar): esos contratos quedaban fuera de impuestos, luz, mantenimiento y
/// ocupación. Ahora «N» es ocupada, y un contrato (ACTUAL, FUTURO o VENCIDO) se guarda sin marca.
/// </para>
/// La misma regla, en SQL, está en <c>SqlTiendaLibre</c> (Infrastructure).
/// </summary>
public static class ReglasTiendaLibre
{
    private static string Normal(string? s) => (s ?? string.Empty).Trim().ToUpperInvariant();

    private static bool EsContrato(string situacion) => situacion is "ACTUAL" or "FUTURO" or "VENCIDO";

    /// <summary>Libre si la marca es «S»/«SI», o si el nombre o la situación de la fila es LIBRE.</summary>
    public static bool EsLibre(string? libre, string? nombre = null, string? situacion = null)
        => Normal(libre) is "S" or "SI" || Normal(nombre) == "LIBRE" || Normal(situacion) == "LIBRE";

    /// <summary>
    /// Lo que se guarda en <c>Padron.Libre</c>: nada para un contrato (aunque la pantalla mande «S» o «N») y «S» para la
    /// fila de una tienda libre.
    /// </summary>
    public static string? ValorAGuardar(string? libre, string? nombre, string? situacion)
    {
        var sit = Normal(situacion);
        if (EsContrato(sit) && Normal(nombre) != "LIBRE")
            return null;

        return EsLibre(libre, nombre, sit) ? "S" : null;
    }
}
