using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Operational;

namespace API_Berruti.Repositories.Operational;

public record ServicioCompra(Servicio Servicio, string OrigenId, string DestinoId);

public interface IIntentosCompraRepository
{
    Task<IReadOnlyList<ServicioCompra>> BuscarServiciosAsync(IReadOnlyCollection<string> servicioIds);
    Task<CreacionIntento> CrearAsync(string identificadorPublico, ItinerarioDto itinerario, SolicitudReserva? solicitud = null, CancellationToken cancellationToken = default);
    Task<IniciarIntentoCompraResponseDto> ConsultarAsync(string identificadorPublico, string intentoId, CancellationToken cancellationToken = default);
    Task<bool> CancelarAsync(string identificadorPublico, string intentoId,
        Func<Pago, CancellationToken, Task<OrdenCheckoutMercadoPago>> cancelarOrden,
        CancellationToken cancellationToken = default) => Task.FromResult(false);
}
