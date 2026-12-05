using System.ComponentModel.DataAnnotations;

namespace API_Berruti.DTOs.Authentication
{
    // Alta pública de pasajero (FIN-023). No tiene rol: la API asigna siempre Pasajero y descarta cualquier campo extra.
    public class SolicitudRegistroDto
    {
        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [StringLength(100, ErrorMessage = "El nombre admite hasta 100 caracteres.")]
        public string Nombre { get; set; } = string.Empty;

        [Required(ErrorMessage = "El correo es obligatorio.")]
        [StringLength(254, ErrorMessage = "El correo admite hasta 254 caracteres.")]
        [EmailAddress(ErrorMessage = "El correo no es válido.")]
        public string Correo { get; set; } = string.Empty;

        [Required(ErrorMessage = "La contraseña es obligatoria.")]
        [StringLength(255, MinimumLength = 8, ErrorMessage = "La contraseña debe tener entre 8 y 255 caracteres.")]
        public string Contrasena { get; set; } = string.Empty;
    }
}
