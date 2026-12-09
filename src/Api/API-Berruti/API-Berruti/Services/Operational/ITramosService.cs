using API_Berruti.DTOs.Operational;

namespace API_Berruti.Services.Operational;

public interface ITramosService
{
    Task<IReadOnlyList<TramoDto>> ListarAsync();
    Task<TramoDto> CrearAsync(TramoDto dto, string actorIdentificadorPublico, DateTime fechaUtc);
    Task<TramoDto> ActualizarAsync(string id, TramoDto dto, string actorIdentificadorPublico, DateTime fechaUtc);
    Task EliminarAsync(string id, string actorIdentificadorPublico, DateTime fechaUtc);
}
