using GaleriaApi.Infrastructure.Repositories;
using Microsoft.Data.SqlClient;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// B-56 del CODIGO 123: el cobro «a cuenta» (<c>aceptarSinSaldo</c> y sin cuotas) se aceptaba para una tienda que no existe, un Reg de otra
/// tienda o que no existe y un contrato anulado, y dejaba un recibo válido sin contrato que entraba a la caja y al tablero. Con una base de
/// verdad (una copia, ver <see cref="BaseDePrueba"/>): cada caso tiene que rechazarse y no dejar ni un movimiento.
/// </summary>
public class CobranzaRegistrarPagoIntegracionTests
{
    [FactIntegracion]
    public async Task RegistrarPago_ATiendaOContratoQueNoCorresponde_SeRechazaYNoDejaNada()
    {
        var (empresaId, tienda) = await UnContratoDeLaCopiaAsync();
        var regDeOtraTienda = await RegDeOtraTiendaAsync(empresaId, tienda);
        var repositorio = new CobranzaRepository(BaseDePrueba.Configuracion());

        var casos = new (string Tienda, int Reg, string Que)[]
        {
            ("ZZZ999", 1, "tienda que no existe"),
            ("ZZZ998", 0, "tienda que no existe y sin Reg"),
            (tienda, regDeOtraTienda, "Reg de otra tienda"),
            (tienda, 999_999_999, "Reg que no existe"),
        };

        var antes = await ContarMovimientosAsync();
        foreach (var (t, reg, que) in casos)
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CobrarACuentaAsync(repositorio, empresaId, t, reg));
            Assert.True(ex.Message.Contains("contrato activo"), $"{que}: el mensaje no explica que falta el contrato: {ex.Message}");
        }

        Assert.Equal(antes, await ContarMovimientosAsync());
    }

    private static Task<(int MovimientoId, string Recibo, string Moneda, string? Afiliado)> CobrarACuentaAsync(
        CobranzaRepository repositorio, int empresaId, string tienda, int reg)
        => repositorio.RegistrarPagoAsync(
            empresaId: empresaId, tienda: tienda, reg: reg, grupo: "ALQUILER", monto: 1m, moneda: "SOLES", tipoCambio: 0m, montoSoles: 0m,
            tipoCambioDiaId: null, obs: "QA B-56", dni: null, afiliado: null, piso: null, fInicio: null, fFinal: null, fechaMod: null,
            usuario: "prueba", fecha: DateTime.Today, aceptarSinSaldo: true, deudaIds: [], asignaciones: []);

    private static async Task<(int EmpresaId, string Tienda)> UnContratoDeLaCopiaAsync()
    {
        var fila = await FilaAsync(
            "SELECT TOP 1 EmpresaId, LTRIM(RTRIM(Puesto)) FROM dbo.PadronActivo WHERE ISNULL(Activo, '') <> 'N' AND Reg IS NOT NULL AND LTRIM(RTRIM(Puesto)) <> '' ORDER BY Reg;");
        Assert.True(fila is not null, "La copia no tiene un contrato activo: no se puede probar B-56.");
        return (Convert.ToInt32(fila![0]), (string)fila[1]);
    }

    private static async Task<int> RegDeOtraTiendaAsync(int empresaId, string tienda)
    {
        var fila = await FilaAsync(
            "SELECT TOP 1 Reg FROM dbo.PadronActivo WHERE EmpresaId = @e AND Reg IS NOT NULL AND LTRIM(RTRIM(Puesto)) <> @t ORDER BY Reg DESC;",
            ("@e", empresaId), ("@t", tienda));
        Assert.True(fila is not null, "La copia tiene contratos de una sola tienda: no se puede probar «Reg de otra tienda».");
        return Convert.ToInt32(fila![0]);
    }

    private static async Task<long> ContarMovimientosAsync()
        => Convert.ToInt64((await FilaAsync("SELECT COUNT_BIG(*) FROM dbo.Movimiento;"))![0]);

    private static async Task<object[]?> FilaAsync(string consulta, params (string Nombre, object Valor)[] parametros)
    {
        await using var conexion = new SqlConnection(BaseDePrueba.CadenaSegura());
        await conexion.OpenAsync();
        await using var comando = new SqlCommand(consulta, conexion);
        foreach (var (nombre, valor) in parametros) comando.Parameters.AddWithValue(nombre, valor);
        await using var lector = await comando.ExecuteReaderAsync();
        if (!await lector.ReadAsync()) return null;
        var valores = new object[lector.FieldCount];
        lector.GetValues(valores);
        return valores;
    }
}
