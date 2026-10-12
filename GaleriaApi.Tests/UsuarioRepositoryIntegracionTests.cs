using GaleriaApi.Infrastructure.Repositories.Auth;
using Microsoft.Data.SqlClient;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// B-54 del CODIGO 123: <c>dbo.sp_Usuario_ObtenerPorId</c> no devuelve <c>IsSuperAdmin</c> ni <c>IsProtectedSystemUser</c>, el mapeo las dejaba
/// en falso y las reglas de Accesos (el usuario protegido, quién es SuperAdmin) no las veían: un SuperAdmin le podía quitar el rol y las
/// galerías a la cuenta de emergencia y, sin su rol, un administrador de galería le restablecía la clave. Las pruebas con repositorios falsos
/// no lo ven (el falso ya trae las marcas): hace falta una base de verdad, una copia (ver <see cref="BaseDePrueba"/>).
/// </summary>
public class UsuarioRepositoryIntegracionTests
{
    [FactIntegracion]
    public async Task ObtenerPorId_TraeLasMarcasDelUsuarioProtegido()
    {
        var protegidoId = await EscalarAsync("SELECT TOP 1 UsuarioId FROM dbo.Usuario WHERE IsProtectedSystemUser = 1 ORDER BY UsuarioId;");
        Assert.True(protegidoId is not null, "La copia no tiene un usuario protegido (IsProtectedSystemUser = 1): no se puede probar B-54.");

        var usuario = await new UsuarioRepository(BaseDePrueba.Configuracion()).ObtenerPorIdAsync(protegidoId!.Value);

        Assert.NotNull(usuario);
        Assert.True(usuario!.IsProtectedSystemUser);
        Assert.True(usuario.IsSuperAdmin);
    }

    [FactIntegracion]
    public async Task ObtenerPorId_DiceLoMismoQueLaListaEnLasMarcasDeTodos()
    {
        var repositorio = new UsuarioRepository(BaseDePrueba.Configuracion());
        var lista = await repositorio.ListarAsync();
        Assert.NotEmpty(lista);

        foreach (var deLaLista in lista)
        {
            var porId = await repositorio.ObtenerPorIdAsync(deLaLista.UsuarioId);
            Assert.NotNull(porId);
            Assert.True(deLaLista.IsSuperAdmin == porId!.IsSuperAdmin, $"IsSuperAdmin del usuario {deLaLista.UsuarioId}: la lista dice {deLaLista.IsSuperAdmin} y por id {porId.IsSuperAdmin}.");
            Assert.True(deLaLista.IsProtectedSystemUser == porId.IsProtectedSystemUser, $"IsProtectedSystemUser del usuario {deLaLista.UsuarioId}: la lista dice {deLaLista.IsProtectedSystemUser} y por id {porId.IsProtectedSystemUser}.");
        }
    }

    [FactIntegracion]
    public async Task ObtenerPorId_DeUnUsuarioQueNoExisteDevuelveNull()
    {
        var usuario = await new UsuarioRepository(BaseDePrueba.Configuracion()).ObtenerPorIdAsync(int.MaxValue);
        Assert.Null(usuario);
    }

    private static async Task<int?> EscalarAsync(string consulta)
    {
        await using var conexion = new SqlConnection(BaseDePrueba.CadenaSegura());
        await conexion.OpenAsync();
        await using var comando = new SqlCommand(consulta, conexion);
        var valor = await comando.ExecuteScalarAsync();
        return valor is null or DBNull ? null : Convert.ToInt32(valor);
    }
}
