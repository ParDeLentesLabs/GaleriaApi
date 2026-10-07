using GaleriaApi.Infrastructure.Repositories;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Las marcas «Alquileres» y «Mantenimiento» del padrón se calculan desde las cuotas con la regla de Cobranza (B-53 del
/// CODIGO 123). La regla sale en dos formas SQL (un escalar por fila y un resumen unido a la lista) y las dos tienen que decir
/// lo mismo. Sin una base de prueba no se puede ejecutar el SQL: aquí se vigila que las dos formas lleven la misma regla y que
/// no se pierdan las condiciones que evitan el error de B-53. La prueba del resultado está en
/// <c>qa-123/herramientas/api/escenario_banderas.py</c> y <c>banderas_superficies.py</c> (sobre la copia Galeria123).
/// </summary>
public class SqlBanderasTests
{
    // «cuota con saldo» y «es una cuota», tal como las escriben las dos formas (cambia solo el alias de Movimiento)
    private const string ConSaldo = "Op = 'I' AND {0}.Recibo IS NULL AND ISNULL({0}.Estado, 0) = 0";
    private const string EsCuota = "Op = 'I' AND {0}.Serie IS NULL AND {0}.Mes IS NOT NULL";

    private static string Quitar(string sql) => string.Join(' ', sql.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [Theory]
    [InlineData("ALQUILER", "CancelaAlquiler")]
    [InlineData("MANTENIMIENTO", "CancelaMantenimiento")]
    public void Escalar_PendienteSiHayCuotasConSaldo_CanceladoSiHayCuotasYNinguna_GuardadaSiNoHayCuotas(string grupo, string columna)
    {
        var sql = Quitar(grupo == "ALQUILER" ? SqlBanderas.Alquiler("p") : SqlBanderas.Mantenimiento("p"));

        // 1.º PENDIENTE: cuotas del concepto, del mismo Reg y de la misma tienda, sin recibo y sin cancelar (lo que Cobranza ofrece)
        Assert.Contains("WHEN EXISTS ( SELECT 1 FROM dbo.Movimiento bq WHERE", sql);
        Assert.Contains("bq.Reg = p.Reg", sql);
        Assert.Contains("bq.Codigo = LTRIM(RTRIM(p.Puesto))", sql);
        Assert.Contains($"UPPER(LTRIM(RTRIM(ISNULL(bq.Grupo, '')))) = '{grupo}'", sql);
        Assert.Contains($"bq.{string.Format(ConSaldo, "bq")}", sql);
        Assert.Contains("THEN 'PENDIENTE'", sql);

        // 2.º CANCELADO: hay cuotas (no recibos) del concepto y ninguna con saldo
        Assert.Contains($"bc.{string.Format(EsCuota, "bc")}", sql);
        Assert.Contains("THEN 'CANCELADO'", sql);

        // 3.º sin cuotas del concepto, la marca guardada
        Assert.EndsWith($"ELSE p.{columna} END)", sql);
        Assert.True(sql.IndexOf("'PENDIENTE'", StringComparison.Ordinal) < sql.IndexOf("'CANCELADO'", StringComparison.Ordinal),
            "PENDIENTE se decide antes que CANCELADO: una cuota con saldo manda sobre las pagadas");
    }

    [Fact]
    public void Resumen_LlevaLaMismaReglaQueElEscalar_ParaLosDosConceptos()
    {
        var sql = Quitar(SqlBanderas.Resumen("p", "bf"));

        foreach (var grupo in new[] { "ALQUILER", "MANTENIMIENTO" })
        {
            Assert.Contains($"MAX(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, '')))) = '{grupo}' AND m.{string.Format(ConSaldo, "m")} THEN 1 ELSE 0 END)", sql);
            Assert.Contains($"MAX(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, '')))) = '{grupo}' AND m.{string.Format(EsCuota, "m")} THEN 1 ELSE 0 END)", sql);
        }

        Assert.Contains("AlqConSaldo", sql);
        Assert.Contains("AlqCuotas", sql);
        Assert.Contains("MantConSaldo", sql);
        Assert.Contains("MantCuotas", sql);
    }

    [Fact]
    public void Resumen_UneConUnaSolaFilaPorContrato_AunqueUnCodigoTraigaEspacios()
    {
        var sql = Quitar(SqlBanderas.Resumen("p", "bf"));

        // Agrupa y une por el código sin espacios: con el código crudo, «0001» y «0001 » eran dos grupos que la comparación
        // de SQL Server une por igual y la lista repetía el contrato.
        Assert.Contains("LTRIM(RTRIM(m.Codigo)) AS Codigo", sql);
        Assert.Contains("GROUP BY m.EmpresaId, m.Reg, LTRIM(RTRIM(m.Codigo))", sql);
        Assert.Contains("bf.Codigo = LTRIM(RTRIM(p.Puesto))", sql);
        Assert.Contains("bf.Reg = p.Reg", sql);
        Assert.Contains("bf.EmpresaId = p.EmpresaId", sql);
        Assert.StartsWith("LEFT JOIN (", sql);
    }

    [Fact]
    public void AlquilerDe_YMantenimientoDe_UsanElResumenYLaMarcaGuardadaSiNoHayCuotas()
    {
        Assert.Equal(
            "(CASE WHEN bf.AlqConSaldo = 1 THEN 'PENDIENTE' WHEN bf.AlqCuotas = 1 THEN 'CANCELADO' ELSE p.CancelaAlquiler END)",
            SqlBanderas.AlquilerDe("p", "bf"));
        Assert.Equal(
            "(CASE WHEN bf.MantConSaldo = 1 THEN 'PENDIENTE' WHEN bf.MantCuotas = 1 THEN 'CANCELADO' ELSE p.CancelaMantenimiento END)",
            SqlBanderas.MantenimientoDe("p", "bf"));
    }

    [Fact]
    public void SinBloqueo_AgregaNolockALasCuotasEnLasDosFormas()
    {
        Assert.DoesNotContain("NOLOCK", SqlBanderas.Alquiler("p"));
        Assert.DoesNotContain("NOLOCK", SqlBanderas.Resumen("p", "bf"));

        Assert.Equal(2, Contar(SqlBanderas.Alquiler("p", sinBloqueo: true), "WITH (NOLOCK)"));
        Assert.Equal(2, Contar(SqlBanderas.Mantenimiento("p", sinBloqueo: true), "WITH (NOLOCK)"));
        Assert.Equal(1, Contar(SqlBanderas.Resumen("p", "bf", sinBloqueo: true), "WITH (NOLOCK)"));
    }

    [Fact]
    public void NingunaFormaLlevaParametros_AsiVaIgualEnUnSelectOEnUnWhere()
    {
        Assert.DoesNotContain("@", SqlBanderas.Alquiler("p"));
        Assert.DoesNotContain("@", SqlBanderas.Mantenimiento("p", sinBloqueo: true));
        Assert.DoesNotContain("@", SqlBanderas.Resumen("p", "bf"));
        Assert.DoesNotContain("@", SqlBanderas.AlquilerDe("p", "bf"));
        Assert.DoesNotContain("@", SqlBanderas.MantenimientoDe("p", "bf"));
    }

    [Fact]
    public void ElAliasDeLaTablaDeContratosSeRespeta()
    {
        var sql = SqlBanderas.Alquiler("pa");

        Assert.Contains("bq.EmpresaId = pa.EmpresaId", sql);
        Assert.Contains("pa.CancelaAlquiler", sql);
        Assert.DoesNotContain("p.Reg", Quitar(sql).Replace("pa.Reg", string.Empty));
    }

    private static int Contar(string texto, string buscado)
    {
        var n = 0;
        for (var i = texto.IndexOf(buscado, StringComparison.Ordinal); i >= 0; i = texto.IndexOf(buscado, i + buscado.Length, StringComparison.Ordinal))
        {
            n++;
        }

        return n;
    }
}
