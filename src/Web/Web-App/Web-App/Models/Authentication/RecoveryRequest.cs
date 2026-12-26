using System.ComponentModel.DataAnnotations;

namespace Web_App.Models.Authentication
{
    // FIN-044: mismas reglas y mensajes de correo que la API.
    public class SolicitudRecuperacionDto
    {
        [Required(ErrorMessage = "El correo es obligatorio.")]
        [EmailAddress(ErrorMessage = "El correo no es válido.")]
        public string Correo { get; set; } = string.Empty;
    }
}
