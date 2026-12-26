namespace Web_App.Models.Administration;

public sealed record AgenciaDto(string Id, string Nombre);
public sealed record AgenciaEscrituraDto(string Nombre);
public sealed record VincularAgenciaDto(string AgenciaId);
public sealed record VincularAgenciaRespuestaDto(UsuarioDirectorioDto Usuario, bool CambioRealizado);
