namespace Web_App.Models.Operational;

/// <summary>Vehículo asignado a una salida; <see cref="VehiculoId"/> nulo significa que no se ofrece plano.</summary>
public class SalidaVehiculoDto
{
    public string SalidaId { get; set; } = string.Empty;
    public DateOnly Fecha { get; set; }
    public string? VehiculoId { get; set; }
    public int? CantidadAsientos { get; set; }
}
