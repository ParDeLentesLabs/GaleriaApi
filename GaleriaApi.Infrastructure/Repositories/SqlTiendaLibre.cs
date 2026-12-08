namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>
/// La regla de <c>ReglasTiendaLibre.EsLibre</c> (Domain) en SQL, para el padrón con alias <c>p</c> (B-65). Se usa en el
/// tablero, Impuestos y Energía: una sola definición de «tienda libre».
/// </summary>
internal static class SqlTiendaLibre
{
    /// <summary>Verdadero cuando la fila <c>p</c> es una tienda libre.</summary>
    public const string EsLibreP = """
        (UPPER(LTRIM(RTRIM(ISNULL(p.Libre, '')))) IN ('S', 'SI')
              OR UPPER(LTRIM(RTRIM(ISNULL(p.Nombre, '')))) = 'LIBRE'
              OR UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) = 'LIBRE')
        """;

    /// <summary>Verdadero cuando la fila <c>p</c> no es una tienda libre (un contrato).</summary>
    public const string NoLibreP = "NOT " + EsLibreP;
}
