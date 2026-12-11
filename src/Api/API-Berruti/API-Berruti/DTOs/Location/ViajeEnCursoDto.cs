namespace API_Berruti.DTOs.Location;

// FIN-029: viaje en curso para el mapa público del inicio. Contrato anónimo: solo servicio, ruta, horario y posición;
// nunca la identidad del cobrador ni datos de pasajeros o compras (lo comprueba tests/Geolocation).
public class ViajeEnCursoDto
{
    public string ServicioId { get; set; } = string.Empty;
    // Nombre de la ruta del catálogo; si el servicio no viene del catálogo, «Origen → Destino».
    public string Ruta { get; set; } = string.Empty;
    public string Origen { get; set; } = string.Empty;
    public string Destino { get; set; } = string.Empty;
    // Hora local de Uruguay, igual que ServicioUbicacionDto.
    public DateTime Salida { get; set; }
    public DateTime Llegada { get; set; }
    public decimal Latitud { get; set; }
    public decimal Longitud { get; set; }
    public double AntiguedadSegundos { get; set; }
}
