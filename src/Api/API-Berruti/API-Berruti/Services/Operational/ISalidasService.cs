using API_Berruti.DTOs.Operational;

namespace API_Berruti.Services.Operational;

public interface ISalidasService
{
    Task<IReadOnlyList<VehiculoDto>> ListarVehiculosAsync();
    Task<IReadOnlyList<SalidaVehiculoDto>> ListarAsync(DateOnly fecha);
    Task<SalidaVehiculoDto> CambiarVehiculoAsync(string salidaId, string vehiculoId);
    Task<VehiculoDto> CambiarMaximoParadosAsync(string vehiculoId, int maximo, string actorIdentificadorPublico, DateTime fechaUtc);
}
