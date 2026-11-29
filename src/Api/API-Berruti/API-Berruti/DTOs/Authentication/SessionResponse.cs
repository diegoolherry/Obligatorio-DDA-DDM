namespace API_Berruti.DTOs.Authentication;

public class RespuestaSesionDto
{
    public string IdentificadorUsuario { get; set; } = string.Empty;
    public RolIngreso Rol { get; set; }
}
