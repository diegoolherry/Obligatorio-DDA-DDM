using System.ComponentModel.DataAnnotations;

namespace API_Berruti.DTOs.Administration;

public sealed class AsignarRolDto
{
    [Required]
    [RegularExpression("^(Pasajero|Cobrador|Administrador)$")]
    public string Rol { get; init; } = string.Empty;
}

public sealed record AsignarRolRespuestaDto(UsuarioDirectorioDto Usuario, bool CambioRealizado);
