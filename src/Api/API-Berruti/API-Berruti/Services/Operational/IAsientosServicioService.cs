using API_Berruti.DTOs.Operational;

namespace API_Berruti.Services.Operational;

public interface IAsientosServicioService
{
    Task<AsientosServicioDto> ConsultarAsync(string servicioId, CancellationToken cancellationToken = default);
}
