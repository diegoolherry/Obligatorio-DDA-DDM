using API_Berruti.DTOs.Catalogo;

namespace API_Berruti.Services.Catalogo;

// La solicitud es válida pero los datos del catálogo no permiten generar (por ejemplo, una ruta sin vehículo). No se guarda nada.
public class GeneracionNoPosibleException(string mensaje) : Exception(mensaje);

public interface IGeneracionServiciosService
{
    // Actor nulo solo para el reinicio local (un seed, no una acción administrativa): no escribe auditoría. El controller siempre pasa el actor autenticado.
    Task<ResultadoGeneracionDto> GenerarAsync(GenerarServiciosDto dto, string? actorIdentificadorPublico = null, DateTime fechaUtc = default);
}
