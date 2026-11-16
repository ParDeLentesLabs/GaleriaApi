using GaleriaApi.Application.Dtos.Auth;

namespace GaleriaApi.Application.Interfaces.Auth;

/// <summary>Datos de contacto y foto de las galerías (Accesos → Galerías, solo SuperAdmin) y la foto para la tarjeta.</summary>
public interface IGaleriasService
{
    Task<ApiResponse<List<EmpresaDto>>> ListarAsync(ActorAccesos actor);
    Task<ApiResponse<EmpresaDto>> ActualizarDatosAsync(int empresaId, ActualizarGaleriaRequestDto request, ActorAccesos actor);
    Task<ApiResponse<EmpresaDto>> SubirFotoAsync(int empresaId, Stream contenido, long tamanioBytes, ActorAccesos actor);
    Task<ApiResponse<EmpresaDto>> QuitarFotoAsync(int empresaId, ActorAccesos actor);

    /// <summary>Guarda el orden en que salen las galerías en todas las listas; devuelve la lista ya ordenada.</summary>
    Task<ApiResponse<List<EmpresaDto>>> GuardarOrdenAsync(GuardarOrdenGaleriasRequestDto request, ActorAccesos actor);

    /// <summary>La foto subida de una galería, para quien entra a ella (o el SuperAdmin); null si no hay o no le corresponde.</summary>
    Task<(byte[] Contenido, string ContentType)?> AbrirFotoAsync(int empresaId, ActorAccesos actor);
}
