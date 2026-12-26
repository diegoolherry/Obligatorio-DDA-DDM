using API_Berruti.DTOs.Administration;

namespace API_Berruti.Services.Administration;

public interface IAgenciasService
{
    Task<IReadOnlyList<AgenciaDto>> ListarAsync(CancellationToken cancellationToken);
    Task<AgenciaDto> CrearAsync(string nombre, string actorIdentificadorPublico, CancellationToken cancellationToken);
    Task<AgenciaDto> RenombrarAsync(string agenciaId, string nombre, string actorIdentificadorPublico, CancellationToken cancellationToken);
    Task<VincularAgenciaRespuestaDto> VincularAsync(string identificadorPublico, string agenciaId, string actorIdentificadorPublico, CancellationToken cancellationToken);
}
