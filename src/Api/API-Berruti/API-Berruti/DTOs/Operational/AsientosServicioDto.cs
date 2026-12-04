namespace API_Berruti.DTOs.Operational;

public class AsientosServicioDto
{
    public string ServicioId { get; set; } = string.Empty;
    public string SalidaId { get; set; } = string.Empty;
    public List<AsientoDisponibilidadDto> Asientos { get; set; } = new();
}

public class AsientoDisponibilidadDto
{
    public int Numero { get; set; }
    public bool Disponible { get; set; }
}
