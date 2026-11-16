using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Application.Services;

/// <summary>
/// El tipo de cambio del día lo escribe la oficina en Mantenimiento → Tipo de Cambio y vale
/// hasta que alguien lo corrija ahí mismo. Cada valor guardado queda en el histórico con su
/// id, y el cobro en dólares se queda con ese id para saber siempre con qué se convirtió.
/// </summary>
public sealed class TipoCambioDiaService : ITipoCambioDiaService
{
    private readonly ITipoCambioDiaRepository _repositorio;
    private readonly IEmpresaRepository _empresaRepository;

    public TipoCambioDiaService(ITipoCambioDiaRepository repositorio, IEmpresaRepository empresaRepository)
    {
        _repositorio = repositorio;
        _empresaRepository = empresaRepository;
    }

    public async Task<TipoCambioDiaDto?> ObtenerVigenteAsync(
        int usuarioId, int empresaId, DateTime? fecha, CancellationToken ct = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        var dia = await _repositorio.ObtenerVigenteAsync(empresaId, fecha?.Date ?? HoraPeru.Hoy(), ct);
        return dia is null ? null : Map(dia);
    }

    public async Task<IReadOnlyList<TipoCambioDiaDto>> ListarAsync(
        int usuarioId, int empresaId, DateTime? desde, DateTime? hasta, bool soloVigentes, int take,
        CancellationToken ct = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        var lista = await _repositorio.ListarAsync(empresaId, desde, hasta, soloVigentes, take, ct);
        return lista.Select(Map).ToList();
    }

    public async Task<TipoCambioDiaDto> GuardarAsync(
        int usuarioId, int empresaId, GuardarTipoCambioDiaDto dto, string usuario, bool puedeCorregir,
        CancellationToken ct = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);

        var hoy = HoraPeru.Hoy();
        var fecha = dto.Fecha?.Date ?? hoy;
        var (valido, error, valor) = ReglasTipoCambioDia.Validar(dto.Valor, fecha, hoy);
        if (!valido)
            throw new ArgumentException(error);

        var motivo = ReglasTipoCambioDia.MotivoParaNoCargar(puedeCorregir, fecha, hoy);
        if (motivo is not null)
            throw new ArgumentException(motivo);

        // Quien solo cobra lo carga una vez: si ya estaba, no lo corrige (eso es del mantenimiento).
        var guardado = await _repositorio.RegistrarAsync(
            empresaId, fecha, valor, usuario, string.IsNullOrWhiteSpace(dto.Observacion) ? null : dto.Observacion.Trim(),
            soloSiNoHay: !puedeCorregir, ct)
            ?? throw new InvalidOperationException(ReglasTipoCambioDia.YaCargadoSinPermiso);

        return Map(guardado);
    }

    private async Task ValidarAccesoAsync(int usuarioId, int empresaId)
    {
        if (!await _empresaRepository.UsuarioTieneAccesoAsync(usuarioId, empresaId))
            throw new UnauthorizedAccessException("Usuario sin acceso a la galeria seleccionada.");
    }

    private static TipoCambioDiaDto Map(TipoCambioDia d) => new()
    {
        TipoCambioDiaId = d.TipoCambioDiaId,
        Fecha           = d.Fecha,
        Valor           = d.Valor,
        Vigente         = d.Vigente,
        Usuario         = d.Usuario,
        Observacion     = d.Observacion,
        FechaRegistro   = d.FechaRegistro,
    };
}
