using API_Berruti.DTOs.Operational;

namespace API_Berruti.Services.Operational;

public interface ITarifasService
{
    Task<IReadOnlyList<TarifaDto>> ListarAsync();
    Task<TarifaDto> CrearAsync(TarifaDto dto, string actorIdentificadorPublico, DateTime fechaUtc);
    Task<TarifaDto> ActualizarAsync(string id, TarifaDto dto, string actorIdentificadorPublico, DateTime fechaUtc);
    Task EliminarAsync(string id, string actorIdentificadorPublico, DateTime fechaUtc);
}
