namespace API_Berruti.DTOs.Administration;

public sealed record UsuarioDirectorioDto(string IdentificadorPublico, string Correo, string? Rol, string? AgenciaId);
