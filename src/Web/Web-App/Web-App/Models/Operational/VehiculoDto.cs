namespace Web_App.Models.Operational;

/// <summary>Vehículo académico ofrecido por la API (S9): configuración de asientos, no flota real.</summary>
public class VehiculoDto
{
    public string Id { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public int CantidadAsientos { get; set; }
    public int MaximoParados { get; set; }
}
