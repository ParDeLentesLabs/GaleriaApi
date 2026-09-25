using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Services;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Quién carga y quién corrige el tipo de cambio del día. Cobranzas no tiene el módulo Tipo de
/// Cambio (le dejaría tocar el de SUNAT), pero sin el valor del día no puede cobrar en dólares:
/// puede cargar el de hoy una vez; corregirlo sigue siendo de la administración.
/// </summary>
public class TipoCambioDiaServiceTests
{
    private const int Usuario = 7;
    private const int Empresa = 3;

    private static (TipoCambioDiaService Servicio, FakeTipoCambioDiaRepository Repo) Crear()
    {
        var repo = new FakeTipoCambioDiaRepository();
        var empresas = new FakeEmpresaRepository();
        return (new TipoCambioDiaService(repo, empresas), repo);
    }

    [Fact]
    public async Task Cobranzas_carga_el_de_hoy_si_todavia_no_hay()
    {
        var (servicio, repo) = Crear();

        var guardado = await servicio.GuardarAsync(
            Usuario, Empresa, new GuardarTipoCambioDiaDto { Valor = 3.41m }, "andrea", puedeCorregir: false);

        Assert.Equal(3.41m, guardado.Valor);
        Assert.Single(repo.Filas, f => f.Vigente);
    }

    [Fact]
    public async Task Cobranzas_no_pisa_el_que_ya_estaba_cargado()
    {
        var (servicio, repo) = Crear();
        await repo.RegistrarAsync(Empresa, HoraPeru.Hoy(), 3.40m, "juan", null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => servicio.GuardarAsync(
            Usuario, Empresa, new GuardarTipoCambioDiaDto { Valor = 3.45m }, "andrea", puedeCorregir: false));

        Assert.Equal(ReglasTipoCambioDia.YaCargadoSinPermiso, ex.Message);
        var vigente = Assert.Single(repo.Filas, f => f.Vigente);
        Assert.Equal(3.40m, vigente.Valor);
    }

    [Fact]
    public async Task Cobranzas_no_carga_el_de_otro_dia()
    {
        var (servicio, repo) = Crear();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => servicio.GuardarAsync(
            Usuario, Empresa, new GuardarTipoCambioDiaDto { Fecha = HoraPeru.Hoy().AddDays(-1), Valor = 3.41m },
            "andrea", puedeCorregir: false));

        Assert.Contains("de hoy", ex.Message);
        Assert.Empty(repo.Filas);
    }

    [Fact]
    public async Task La_administracion_corrige_y_el_anterior_queda_en_el_historico()
    {
        var (servicio, repo) = Crear();
        await repo.RegistrarAsync(Empresa, HoraPeru.Hoy(), 3.40m, "andrea", null);

        var guardado = await servicio.GuardarAsync(
            Usuario, Empresa, new GuardarTipoCambioDiaDto { Valor = 3.45m }, "juan", puedeCorregir: true);

        Assert.Equal(3.45m, guardado.Valor);
        Assert.Equal(2, repo.Filas.Count);
        Assert.Equal(3.45m, Assert.Single(repo.Filas, f => f.Vigente).Valor);
    }

    private sealed class FakeTipoCambioDiaRepository : ITipoCambioDiaRepository
    {
        public List<TipoCambioDia> Filas { get; } = [];

        public Task<TipoCambioDia?> ObtenerVigenteAsync(int empresaId, DateTime fecha, CancellationToken ct = default)
            => Task.FromResult(Filas.FirstOrDefault(f => f.EmpresaId == empresaId && f.Fecha == fecha.Date && f.Vigente));

        public Task<TipoCambioDia?> ObtenerPorIdAsync(int empresaId, int tipoCambioDiaId, CancellationToken ct = default)
            => Task.FromResult(Filas.FirstOrDefault(f => f.EmpresaId == empresaId && f.TipoCambioDiaId == tipoCambioDiaId));

        public Task<IReadOnlyList<TipoCambioDia>> ListarAsync(
            int empresaId, DateTime? desde, DateTime? hasta, bool soloVigentes, int take, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<TipoCambioDia>>(Filas.Where(f => f.EmpresaId == empresaId).ToList());

        public Task<TipoCambioDia?> RegistrarAsync(
            int empresaId, DateTime fecha, decimal valor, string? usuario, string? observacion,
            bool soloSiNoHay = false, CancellationToken ct = default)
        {
            var anterior = Filas.FirstOrDefault(f => f.EmpresaId == empresaId && f.Fecha == fecha.Date && f.Vigente);
            if (anterior is not null && soloSiNoHay)
                return Task.FromResult<TipoCambioDia?>(null);

            if (anterior is not null)
            {
                Filas.Remove(anterior);
                Filas.Add(new TipoCambioDia
                {
                    TipoCambioDiaId = anterior.TipoCambioDiaId, EmpresaId = anterior.EmpresaId, Fecha = anterior.Fecha,
                    Valor = anterior.Valor, Vigente = false, Usuario = anterior.Usuario,
                    Observacion = anterior.Observacion, FechaRegistro = anterior.FechaRegistro,
                });
            }

            var nueva = new TipoCambioDia
            {
                TipoCambioDiaId = Filas.Count + 1, EmpresaId = empresaId, Fecha = fecha.Date, Valor = valor,
                Vigente = true, Usuario = usuario, Observacion = observacion, FechaRegistro = DateTime.UtcNow,
            };
            Filas.Add(nueva);
            return Task.FromResult<TipoCambioDia?>(nueva);
        }
    }

    /// <summary>El usuario de las pruebas tiene acceso a la galería 3.</summary>
    private sealed class FakeEmpresaRepository : IEmpresaRepository
    {
        public Task<List<Empresa>> ListarActivasAsync() => Task.FromResult(new List<Empresa>());
        public Task<List<Empresa>> ListarPorUsuarioAsync(int usuarioId) => Task.FromResult(new List<Empresa>());
        public Task<Empresa?> ObtenerPorIdAsync(int empresaId) => Task.FromResult<Empresa?>(null);
        public Task<bool> UsuarioTieneAccesoAsync(int usuarioId, int empresaId)
            => Task.FromResult(usuarioId == Usuario && empresaId == Empresa);
        public Task<bool> AsignarUsuarioAEmpresaAsync(int usuarioId, int empresaId) => Task.FromResult(true);
        public Task<bool> RevocarUsuarioDeEmpresaAsync(int usuarioId, int empresaId) => Task.FromResult(true);
        public Task ReemplazarEmpresasDeUsuarioAsync(int usuarioId, IReadOnlyCollection<int> empresaIds) => Task.CompletedTask;
    }
}
