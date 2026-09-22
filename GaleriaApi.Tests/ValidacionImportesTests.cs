using System.ComponentModel.DataAnnotations;
using System.Globalization;
using GaleriaApi.Application.Dtos;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// El importe de Generar Deudas y el monto de Deudas Varias se validan en decimal: cero se
/// rechaza, cualquier importe positivo pasa y el resultado no depende de la cultura del servidor.
/// </summary>
public class ValidacionImportesTests
{
    private static List<ValidationResult> Validar(object dto, string propiedad, decimal valor)
    {
        var errores = new List<ValidationResult>();
        Validator.TryValidateProperty(valor, new ValidationContext(dto) { MemberName = propiedad }, errores);
        return errores;
    }

    [Theory]
    [InlineData("es-ES")]
    [InlineData("es-PE")]
    [InlineData("en-US")]
    public void El_importe_cero_se_rechaza_y_los_positivos_pasan_en_cualquier_cultura(string cultura)
    {
        var anterior = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(cultura);
        try
        {
            var linea = new DeudaLineaDto();
            Assert.Equal("El importe debe ser mayor a cero.", Assert.Single(Validar(linea, nameof(DeudaLineaDto.Importe), 0m)).ErrorMessage);
            Assert.Single(Validar(linea, nameof(DeudaLineaDto.Importe), -5m));
            Assert.Empty(Validar(linea, nameof(DeudaLineaDto.Importe), 0.01m));
            Assert.Empty(Validar(linea, nameof(DeudaLineaDto.Importe), 1_250_000.50m));

            var varias = new GenerarDeudasVariasDto();
            Assert.Equal("El monto debe ser mayor a cero.", Assert.Single(Validar(varias, nameof(GenerarDeudasVariasDto.Monto), 0m)).ErrorMessage);
            Assert.Empty(Validar(varias, nameof(GenerarDeudasVariasDto.Monto), 10m));
        }
        finally
        {
            CultureInfo.CurrentCulture = anterior;
        }
    }
}
