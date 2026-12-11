using API_Berruti.DTOs.Operational;

namespace API_Berruti.Services.Operational;

public interface IParadasService
{
    Task<IReadOnlyList<ParadaDto>> ListarAsync();
    Task<ParadaDto> CrearAsync(ParadaDto dto, string actorIdentificadorPublico, DateTime fechaUtc);
    Task<ParadaDto> ActualizarAsync(string id, ParadaDto dto, string actorIdentificadorPublico, DateTime fechaUtc);
    Task EliminarAsync(string id);
}
