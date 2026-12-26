using System.ComponentModel.DataAnnotations;

namespace Web_App.Components.Admin;

// Mismas reglas que la API (obligatorio, hasta 100 caracteres); el recorte de espacios lo hace ella.
public sealed class FormularioAgencia
{
    [Required(ErrorMessage = "Ingresá el nombre.")]
    [StringLength(100, ErrorMessage = "El nombre admite hasta 100 caracteres.")]
    public string Nombre { get; set; } = string.Empty;
}
