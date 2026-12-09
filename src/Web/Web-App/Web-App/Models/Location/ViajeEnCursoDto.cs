namespace Web_App.Models.Location;

// Copia web de ViajeEnCursoDto de la API (FIN-029, GET api/mapa/viajes). Salida y Llegada son hora local de Uruguay.
public class ViajeEnCursoDto
{
    public string ServicioId { get; set; } = string.Empty;
    public string Ruta { get; set; } = string.Empty;
    public string Origen { get; set; } = string.Empty;
    public string Destino { get; set; } = string.Empty;
    public DateTime Salida { get; set; }
    public DateTime Llegada { get; set; }
    public decimal Latitud { get; set; }
    public decimal Longitud { get; set; }
    public double AntiguedadSegundos { get; set; }
}
