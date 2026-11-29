namespace API_Berruti.DTOs.Authentication
{
    public class RespuestaIngresoDto
    {
        public string IdentificadorUsuario { get; set; } = string.Empty;

        public RolIngreso Rol { get; set; }

        public string Token { get; set; } = string.Empty;

        public string VenceEnUtc { get; set; } = string.Empty;
    }
}
