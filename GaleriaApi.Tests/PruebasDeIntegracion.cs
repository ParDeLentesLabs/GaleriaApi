using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Una prueba de integración usa una base de datos de verdad, así que escribe. Nunca contra GaleriaDev, GaleriaQA ni producción
/// (B-13 del CODIGO 123: sin filtro, las dos pruebas del ingreso arrancaban la API entera contra GaleriaDev como <c>sa</c> y sus
/// sembradores escribían al arrancar, aunque la prueba no hiciera nada).
/// <para>Solo corren si se define <see cref="Variable"/> con la cadena de conexión de UNA COPIA (por ejemplo Galeria123, que arma
/// <c>qa-123/herramientas/entorno123.sh</c>); sin ella salen «omitidas» y no abren ninguna conexión.</para>
/// </summary>
public static class BaseDePrueba
{
    public const string Variable = "GALERIA_TEST_CONNECTION";

    // Cualquier base cuyo nombre contenga alguna de estas palabras se rechaza aunque alguien la ponga a propósito.
    private static readonly string[] Prohibidas = ["GaleriaDev", "GaleriaQA", "prod"];

    /// <summary>La cadena de la copia, o null si no se pidió correr las pruebas de integración.</summary>
    public static string? Cadena
        => Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } cadena ? cadena : null;

    /// <summary>La cadena de la copia, después de comprobar que es de una copia: con base explícita y que no sea GaleriaDev, GaleriaQA ni producción.</summary>
    public static string CadenaSegura()
    {
        var cadena = Cadena ?? throw new InvalidOperationException($"Defina {Variable} con la cadena de conexión de una copia de la base.");
        return Validar(cadena);
    }

    /// <summary>Rechaza una cadena sin base explícita (el login podría caer en GaleriaDev) o de una base que no es una copia.</summary>
    public static string Validar(string cadena)
    {
        var baseDeDatos = new SqlConnectionStringBuilder(cadena).InitialCatalog;
        if (string.IsNullOrWhiteSpace(baseDeDatos))
            throw new InvalidOperationException($"{Variable} tiene que nombrar la base (Database=…): sin ella el login puede caer en GaleriaDev.");
        if (Prohibidas.Any(p => baseDeDatos.Contains(p, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(
                $"{Variable} apunta a «{baseDeDatos}»: las pruebas de integración escriben y solo van contra una copia (por ejemplo Galeria123), " +
                "nunca contra GaleriaDev, GaleriaQA ni producción.");
        return cadena;
    }

    /// <summary>La configuración que leen los repositorios (<c>ConnectionStrings:DefaultConnection</c>) apuntando a la copia.</summary>
    public static IConfiguration Configuracion()
        => new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:DefaultConnection"] = CadenaSegura() })
            .Build();
}

/// <summary>Un <c>[Fact]</c> que se omite mientras no se defina <see cref="BaseDePrueba.Variable"/> (la cadena de una copia).</summary>
public sealed class FactIntegracionAttribute : FactAttribute
{
    public FactIntegracionAttribute()
    {
        if (BaseDePrueba.Cadena is null)
        {
            Skip = $"Defina {BaseDePrueba.Variable} con la cadena de conexión de una copia de la base (nunca GaleriaDev ni GaleriaQA) para correrla.";
        }
    }
}

public class BaseDePruebaTests
{
    [Theory]
    [InlineData("Server=127.0.0.1,14331;Database=GaleriaDev;User Id=sa;Password=x")]
    [InlineData("Server=127.0.0.1,14331;Database=galeriadev;User Id=sa;Password=x")]
    [InlineData("Server=x;Initial Catalog=GaleriaQA;User Id=sa;Password=x")]
    [InlineData("Server=x;Database=GaleriaProd;User Id=sa;Password=x")]
    [InlineData("Server=x;User Id=sa;Password=x")]
    public void RechazaLasBasesQueNoSonUnaCopia(string cadena)
    {
        Assert.Throws<InvalidOperationException>(() => BaseDePrueba.Validar(cadena));
    }

    [Theory]
    [InlineData("Server=127.0.0.1,14331;Database=Galeria123;User Id=sa;Password=x")]
    [InlineData("Server=x;Initial Catalog=GaleriaCopiaDePrueba;User Id=sa;Password=x")]
    public void AceptaUnaCopia(string cadena)
    {
        Assert.Equal(cadena, BaseDePrueba.Validar(cadena));
    }
}
