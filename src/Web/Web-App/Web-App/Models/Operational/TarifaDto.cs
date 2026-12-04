namespace Web_App.Models.Operational;

public class TarifaDto
{
    public string? Id { get; set; }
    public string TramoId { get; set; } = string.Empty;
    public decimal Importe { get; set; }
    public DateTime VigenteDesde { get; set; }
    public DateTime VigenteHasta { get; set; }
    // Solo lectura: la API la informa; guardar desde el administrador siempre la deja como no estimada.
    public bool Estimada { get; set; }
}
