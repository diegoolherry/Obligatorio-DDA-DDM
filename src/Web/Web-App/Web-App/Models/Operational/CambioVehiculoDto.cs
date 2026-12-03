using System.ComponentModel.DataAnnotations;

namespace Web_App.Models.Operational;

public class CambioVehiculoDto
{
    [Required] public string VehiculoId { get; set; } = string.Empty;
}
