using System.ComponentModel.DataAnnotations;

namespace API_Berruti.DTOs.Authentication
{
    // FIN-044: la contraseña nueva sigue la regla del registro.
    public class SolicitudRestablecimientoDto
    {
        [Required(ErrorMessage = "El token es obligatorio.")]
        public string Token { get; set; } = string.Empty;

        [Required(ErrorMessage = "La contraseña es obligatoria.")]
        [StringLength(255, MinimumLength = 8, ErrorMessage = "La contraseña debe tener entre 8 y 255 caracteres.")]
        public string ContrasenaNueva { get; set; } = string.Empty;
    }
}
