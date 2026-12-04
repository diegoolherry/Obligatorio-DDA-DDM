using API_Berruti.DTOs.Catalogo;

namespace API_Berruti.Services.Catalogo;

// La solicitud es válida pero los datos del catálogo no permiten generar (por ejemplo, una ruta sin vehículo). No se guarda nada.
public class GeneracionNoPosibleException(string mensaje) : Exception(mensaje);

public interface IGeneracionServiciosService
{
    Task<ResultadoGeneracionDto> GenerarAsync(GenerarServiciosDto dto);
}
