namespace GaleriaApi.Domain.Services;

/// <summary>
/// Hora de la galería: Perú, UTC−5 todo el año (no hay horario de verano).
/// <para>La API y el SQL Server corren en UTC, así que <c>DateTime.Today</c> y <c>GETDATE()</c>
/// dan el día siguiente desde las 19:00 de Lima: un cobro de la noche quedaba con fecha de
/// mañana mientras el recibo impreso decía hoy, y la caja no cuadraba por día.</para>
/// </summary>
public static class HoraPeru
{
    public static readonly TimeSpan Desfase = TimeSpan.FromHours(-5);

    /// <summary>SQL: hoy en Lima, sea cual sea la zona horaria del servidor.</summary>
    public const string SqlHoy = "CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS date)";

    /// <summary>SQL: fecha y hora de Lima, como <c>datetime</c> sin zona.</summary>
    public const string SqlAhora = "CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS datetime)";

    /// <summary>Fecha y hora de Lima. <paramref name="utc"/> sirve para las pruebas.</summary>
    public static DateTime Ahora(DateTime? utc = null)
        => DateTime.SpecifyKind((utc ?? DateTime.UtcNow) + Desfase, DateTimeKind.Unspecified);

    /// <summary>Fecha de hoy en Lima.</summary>
    public static DateTime Hoy(DateTime? utc = null) => Ahora(utc).Date;
}
