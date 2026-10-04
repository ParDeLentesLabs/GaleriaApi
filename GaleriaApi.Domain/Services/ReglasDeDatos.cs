namespace GaleriaApi.Domain.Services;

/// <summary>
/// Reglas comunes de mes, año, fecha, monto y lectura para lo que se graba (B-07 del CODIGO 123): antes pasaban mes −1 o
/// 0, año 0, fechas del año 1 o 9999, montos de 0,001 (que se guardan como 0,00) y lecturas negativas. Cada una devuelve
/// el motivo para el usuario, o null si está bien.
/// </summary>
public static class ReglasDeDatos
{
    public const int AnnoMinimo = 1900;
    public const int AnnoMaximo = 2100;

    public static string? MotivoMes(int mes)
        => mes is < 1 or > 12 ? "El mes debe estar entre 1 y 12." : null;

    public static string? MotivoAnno(int anno)
        => anno is < AnnoMinimo or > AnnoMaximo ? $"El año debe estar entre {AnnoMinimo} y {AnnoMaximo}." : null;

    /// <param name="nombre">Cómo se llama la fecha en la pantalla, con su artículo: «la fecha del gasto».</param>
    public static string? MotivoFecha(DateTime fecha, string nombre)
        => fecha.Year is < AnnoMinimo or > AnnoMaximo
            ? $"{char.ToUpperInvariant(nombre[0])}{nombre[1..]} ({fecha:dd/MM/yyyy}) no es válida: tiene que estar entre {AnnoMinimo} y {AnnoMaximo}."
            : null;

    /// <summary>Un importe que se cobra o se paga: al céntimo tiene que quedar mayor que cero (0,001 se guardaba como 0,00).</summary>
    public static string? MotivoMonto(decimal monto, string nombre = "El monto")
        => Math.Round(monto, 2, MidpointRounding.AwayFromZero) <= 0 ? $"{nombre} debe ser mayor a cero." : null;

    /// <summary>Una lectura de medidor: cero vale (medidor nuevo), negativa no.</summary>
    public static string? MotivoLectura(decimal lectura)
        => lectura < 0 ? "Una lectura no puede ser negativa." : null;

    /// <summary>Lanza <see cref="ArgumentException"/> con el primer motivo que encuentre.</summary>
    public static void Exigir(params string?[] motivos)
    {
        foreach (var motivo in motivos)
        {
            if (motivo is not null)
            {
                throw new ArgumentException(motivo);
            }
        }
    }
}
