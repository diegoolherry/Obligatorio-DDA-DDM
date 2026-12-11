namespace Web_App.Models.Purchase;

public sealed class AsientosServicioDto
{
    public string ServicioId { get; set; } = string.Empty;
    public string SalidaId { get; set; } = string.Empty;
    public List<AsientoDisponibilidadDto> Asientos { get; set; } = null!;
}

public sealed class AsientoDisponibilidadDto
{
    public int Numero { get; set; }
    public bool Disponible { get; set; }
}
