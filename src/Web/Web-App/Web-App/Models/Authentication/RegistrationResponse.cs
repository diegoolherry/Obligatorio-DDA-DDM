namespace Web_App.Models.Authentication
{
    // Respuesta 201 del alta: sin token ni sesión.
    public class RespuestaRegistroDto
    {
        public string Correo { get; set; } = string.Empty;

        public string Rol { get; set; } = string.Empty;
    }
}
