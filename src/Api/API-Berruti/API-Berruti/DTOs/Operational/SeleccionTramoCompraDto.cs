using System.ComponentModel.DataAnnotations;

namespace API_Berruti.DTOs.Operational;

public class SeleccionTramoCompraDto
{
    [Range(1, int.MaxValue)]
    public int Orden { get; set; }

    [Required]
    public string ServicioId { get; set; } = string.Empty;

    // Opcional: sin número, el asiento se asigna automáticamente.
    [Range(1, int.MaxValue)]
    public int? NumeroAsiento { get; set; }
}
