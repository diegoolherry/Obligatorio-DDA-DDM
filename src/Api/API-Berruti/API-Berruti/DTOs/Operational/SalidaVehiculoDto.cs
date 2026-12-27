using System.ComponentModel.DataAnnotations;
using API_Berruti.Models.Operational;

namespace API_Berruti.DTOs.Operational;

// FIN-002 S9: vehículo académico seleccionable para una salida.
public class VehiculoDto
{
    public string Id { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public int CantidadAsientos { get; set; }
    // FIN-048: lugares parados por segmento en las salidas con este modelo.
    public int MaximoParados { get; set; }
}

// FIN-002 S9: salida fechada con su vehículo; nulo en salidas anteriores a FIN-002.
public class SalidaVehiculoDto
{
    public string SalidaId { get; set; } = string.Empty;
    public DateOnly Fecha { get; set; }
    public string? VehiculoId { get; set; }
    public int? CantidadAsientos { get; set; }
}

public class CambioVehiculoDto
{
    [Required] public string VehiculoId { get; set; } = string.Empty;
}

public class MaximoParadosDto
{
    [Required, Range(0, Vehiculo.MaximoParadosPermitido)]
    public int? MaximoParados { get; set; }
}
