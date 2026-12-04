namespace API_Berruti.DTOs.Location;

// Una página de servicios del día: Items de la página pedida y Total de servicios del día (todas las páginas).
public class PaginaServiciosUbicacionDto
{
    public IReadOnlyList<ServicioUbicacionDto> Items { get; set; } = [];
    public int Total { get; set; }
    public int Pagina { get; set; }
    public int Tamano { get; set; }
}
