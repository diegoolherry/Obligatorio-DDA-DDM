using System.ComponentModel.DataAnnotations;

namespace API_Berruti.DTOs.Administration;

public sealed class AgenciaEscrituraDto
{
    [Required, StringLength(100)]
    public string Nombre { get; init; } = string.Empty;
}

public sealed record AgenciaDto(string Id, string Nombre);

public sealed class VincularAgenciaDto
{
    [Required, StringLength(36)]
    public string AgenciaId { get; init; } = string.Empty;
}

public sealed record VincularAgenciaRespuestaDto(UsuarioDirectorioDto Usuario, bool CambioRealizado);
