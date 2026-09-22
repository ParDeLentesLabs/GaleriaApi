using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface ILocalComercialService
{
    Task<IReadOnlyList<LocalComercialDto>> ListarPorEmpresaAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LocalComercialDto>> ListarPorPisoAsync(int usuarioId, int empresaId, int pisoId, CancellationToken cancellationToken = default);
    Task<LocalComercialDto?> ObtenerPorIdAsync(int usuarioId, int empresaId, int tiendaId, CancellationToken cancellationToken = default);
    Task<LocalComercialDto> CrearAsync(int usuarioId, int empresaId, LocalComercialSaveDto dto, CancellationToken cancellationToken = default);
    Task<LocalComercialDto?> ActualizarAsync(int usuarioId, int empresaId, int tiendaId, LocalComercialSaveDto dto, CancellationToken cancellationToken = default);
    Task<bool> EliminarAsync(int usuarioId, int empresaId, int tiendaId, CancellationToken cancellationToken = default);

    // Propietarios
    Task<IReadOnlyList<LocalComercialPropietarioDto>> ListarPropietariosAsync(int usuarioId, int empresaId, int tiendaId, CancellationToken cancellationToken = default);
    Task<LocalComercialPropietarioDto> AgregarPropietarioAsync(int usuarioId, int empresaId, int tiendaId, LocalComercialPropietarioSaveDto dto, CancellationToken cancellationToken = default);
    Task<LocalComercialPropietarioDto?> ActualizarPropietarioAsync(int usuarioId, int empresaId, int tiendaId, int propietarioId, LocalComercialPropietarioSaveDto dto, CancellationToken cancellationToken = default);
    Task<bool> EliminarPropietarioAsync(int usuarioId, int empresaId, int tiendaId, int propietarioId, CancellationToken cancellationToken = default);

    // Documentos
    Task<IReadOnlyList<TiendaDocumentoDto>> ListarDocumentosAsync(int usuarioId, int empresaId, int tiendaId, CancellationToken ct = default);
    Task<TiendaDocumentoDto> SubirDocumentoAsync(int usuarioId, int empresaId, int tiendaId, Stream contenido, string nombreOriginal, string contentType, long tamanioBytes, string tipo, CancellationToken ct = default);
    Task<(TiendaDocumentoDto doc, Stream stream)?> ObtenerArchivoAsync(int usuarioId, int empresaId, int tiendaId, int docId, CancellationToken ct = default);
    Task<bool> EliminarDocumentoAsync(int usuarioId, int empresaId, int tiendaId, int docId, CancellationToken ct = default);

    // Validaciones
    Task<LocalComercialDto?> VerificarCodigoAsync(int usuarioId, int empresaId, string codigo, int? excluirId, CancellationToken ct = default);
}
