namespace Web_App.Models.Administration;

public sealed record UsuarioDirectorioDto(string IdentificadorPublico, string Correo, string? Rol, string? AgenciaId = null);
