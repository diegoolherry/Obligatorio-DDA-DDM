using System.ComponentModel.DataAnnotations;

namespace API_Berruti.DTOs.Assistant;

public class PreguntaAsistenteDto
{
    public Guid ConversacionId { get; set; }
    [Required, MinLength(2), MaxLength(1000)]
    public string Pregunta { get; set; } = string.Empty;
}
