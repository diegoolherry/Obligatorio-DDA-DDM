namespace API_Berruti.DTOs.Authentication
{
    // Confirmación del alta: no abre sesión ni emite token; el cliente vuelve al ingreso con el correo.
    public class RespuestaRegistroDto
    {
        public string Correo { get; set; } = string.Empty;

        public RolIngreso Rol { get; set; } = RolIngreso.Pasajero;
    }
}
