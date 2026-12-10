namespace GaleriaApi.Application.Dtos.Auth;

/// <summary>
/// Quién hace un cambio en Accesos. Los SuperAdmin ven y cambian todo; un administrador de galería (AdminGaleria) solo
/// a los usuarios de sus galerías y nunca a un SuperAdmin ni a sí mismo.
/// </summary>
/// <param name="SesionId">La sesión desde la que actúa: no se le cierra cuando el cambio la alcanza.</param>
/// <param name="EmpresaId">La galería en la que está trabajando (la del token): ahí se dan y se quitan los roles (S-30).</param>
public sealed record ActorAccesos(int? UsuarioId, bool EsSuperAdmin, Guid? SesionId = null, int? EmpresaId = null);

/// <summary>De dónde y con qué sesión llega la elección de galería.</summary>
public sealed record ContextoDeSesion(Guid? SesionActual, string? Ip, string? Navegador);
