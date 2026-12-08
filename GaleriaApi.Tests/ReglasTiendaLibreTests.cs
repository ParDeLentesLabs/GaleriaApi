using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// B-65 del CODIGO 123: un contrato registrado por la pantalla quedaba con <c>Padron.Libre</c> en «S» o «N» y el tablero,
/// Impuestos, Energía y Gastos de Mantenimiento lo tomaban por tienda libre.
/// </summary>
public sealed class ReglasTiendaLibreTests
{
    [Theory]
    [InlineData("S", "JUAN PEREZ", "")]
    [InlineData(" si ", "JUAN PEREZ", null)]
    [InlineData(null, "LIBRE", "")]
    [InlineData("", " libre ", "ACTUAL")]
    [InlineData(null, "JUAN PEREZ", "LIBRE")]
    public void Es_libre_con_la_marca_S_o_el_nombre_o_la_situacion_LIBRE(string? libre, string? nombre, string? situacion)
        => Assert.True(ReglasTiendaLibre.EsLibre(libre, nombre, situacion));

    [Theory]
    [InlineData(null, "JUAN PEREZ", "ACTUAL")]      // contratos migrados de FoxPro
    [InlineData("", "JUAN PEREZ", "ACTUAL")]
    [InlineData("N", "JUAN PEREZ", "ACTUAL")]       // antes, «N» contaba como libre
    [InlineData("n", "JUAN PEREZ", "VENCIDO")]
    [InlineData("L", "JUAN PEREZ", "")]             // marcas viejas de FoxPro que no son «S»
    public void No_es_libre_sin_esas_marcas(string? libre, string? nombre, string? situacion)
        => Assert.False(ReglasTiendaLibre.EsLibre(libre, nombre, situacion));

    [Theory]
    [InlineData("S", "ACTUAL")]   // Ver Padrón → Agregar con una tienda libre del catálogo
    [InlineData("N", "ACTUAL")]   // Modificar
    [InlineData("S", "FUTURO")]
    [InlineData("S", "VENCIDO")]
    [InlineData(null, "ACTUAL")]
    public void Un_contrato_se_guarda_sin_marca_de_libre(string? libre, string situacion)
    {
        var guardado = ReglasTiendaLibre.ValorAGuardar(libre, "JUAN PEREZ", situacion);

        Assert.Null(guardado);
        Assert.False(ReglasTiendaLibre.EsLibre(guardado, "JUAN PEREZ", situacion));
    }

    [Theory]
    [InlineData("S", "JUAN PEREZ", "")]       // Modificar con «S — Libre»: la pantalla vacía la situación
    [InlineData("S", "JUAN PEREZ", "LIBRE")]
    [InlineData(null, "LIBRE", "ACTUAL")]     // la fila de una tienda libre en el padrón
    [InlineData("N", "LIBRE", "")]
    public void La_fila_de_una_tienda_libre_se_guarda_con_S(string? libre, string? nombre, string? situacion)
        => Assert.Equal("S", ReglasTiendaLibre.ValorAGuardar(libre, nombre, situacion));

    [Fact]
    public void Una_fila_sin_situacion_ni_marca_se_guarda_sin_marca()
        => Assert.Null(ReglasTiendaLibre.ValorAGuardar("N", "JUAN PEREZ", ""));
}
