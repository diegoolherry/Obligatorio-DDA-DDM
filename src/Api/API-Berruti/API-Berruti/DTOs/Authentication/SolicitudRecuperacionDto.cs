using System.ComponentModel.DataAnnotations;

namespace API_Berruti.DTOs.Authentication
{
    // FIN-044: mismas reglas de correo que el ingreso.
    public class SolicitudRecuperacionDto
    {
        [Required(ErrorMessage = "El correo es obligatorio.")]
        [EmailAddress(ErrorMessage = "El correo no es válido.")]
        public string Correo { get; set; } = string.Empty;
    }
}
