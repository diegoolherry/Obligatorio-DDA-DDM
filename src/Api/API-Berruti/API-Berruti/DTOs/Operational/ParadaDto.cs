using System.ComponentModel.DataAnnotations;

namespace API_Berruti.DTOs.Operational;

public class ParadaDto
{
    public string? Id { get; set; }
    [Required, StringLength(100, MinimumLength = 1)]
    public string Nombre { get; set; } = string.Empty;
    // FIN-021: obligatorias al crear o editar; el servicio valida rango y decimales.
    public decimal? Latitud { get; set; }
    public decimal? Longitud { get; set; }
}
