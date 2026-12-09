namespace Web_App.Models.Administration;

public sealed record AsignarRolDto(string Rol);
public sealed record AsignarRolRespuestaDto(UsuarioDirectorioDto Usuario, bool CambioRealizado);
