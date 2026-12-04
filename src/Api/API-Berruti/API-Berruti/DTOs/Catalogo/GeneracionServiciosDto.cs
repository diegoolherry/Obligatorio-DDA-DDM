using API_Berruti.Models.Operational;

namespace API_Berruti.DTOs.Catalogo;

// FIN-017 T4: capacidad y política ya no se eligen en la solicitud. La capacidad la fija el vehículo de cada ruta
// y los servicios generados asignan asiento. Los campos se conservan para no romper a quien los envíe, pero se
// rechazan si piden otra cosa en vez de ignorarse en silencio.
public class GenerarServiciosDto
{
    public DateOnly? Desde { get; set; }
    public DateOnly? Hasta { get; set; }
    // Debe omitirse: la capacidad de cada servicio es la cantidad de asientos del vehículo de su ruta.
    public int? Capacidad { get; set; }
    // Opcional: solo se acepta AsignacionAutomatica.
    public PoliticaAsiento? PoliticaAsiento { get; set; }
}

public class ResultadoGeneracionDto
{
    public DateOnly Desde { get; set; }
    public DateOnly Hasta { get; set; }
    public int ServiciosCreados { get; set; }
    public int ServiciosExistentes { get; set; }
    public int TramosCreados { get; set; }
    public int SalidasCreadas { get; set; }
    public int SalidasExistentes { get; set; }
}
