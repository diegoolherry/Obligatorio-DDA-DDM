using API_Berruti.DTOs.Operational;

namespace API_Berruti.Services.Operational;

public interface IServiciosService
{
    Task<IReadOnlyList<ServicioDto>> ListarAsync(DateOnly? dia = null);
    Task<ServicioDto> CrearAsync(ServicioDto dto, string actorIdentificadorPublico, DateTime fechaUtc);
    Task<ServicioDto> ActualizarAsync(string id, ServicioDto dto, string actorIdentificadorPublico, DateTime fechaUtc);
    Task EliminarAsync(string id, string actorIdentificadorPublico, DateTime fechaUtc);
}
