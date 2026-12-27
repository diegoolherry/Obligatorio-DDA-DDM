using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Operational;
using Microsoft.EntityFrameworkCore.Storage;

namespace API_Berruti.Repositories.Operational;

// Salidas bloqueadas (FOR UPDATE, en orden de id) y lo que se leyó antes de bloquearlas, para detectar cambios.
public sealed record SalidasBloqueadas(
    IReadOnlyDictionary<string, (string? SalidaId, PoliticaAsiento Politica)> ServiciosIniciales,
    IReadOnlyDictionary<string, DateOnly> Fechas);

// Los pasos con los que la compra web toma asientos, dentro de la transacción de quien llama. El mostrador usa los mismos
// para que exista una sola regla de bloqueo, revalidación, ocupación y asignación.
public interface ISeleccionCompra
{
    Task<SalidasBloqueadas> BloquearSalidasAsync(ItinerarioDto itinerario, IDbContextTransaction transaccion, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<string, ServicioCompra>> ValidarOfertaAsync(ItinerarioDto itinerario, SalidasBloqueadas bloqueadas, CancellationToken cancellationToken);
    Task<(List<TramoIntentoCompra> Tramos, List<HoldAsiento> Holds)> AsignarAsientosAsync(
        string intentoId,
        ItinerarioDto itinerario,
        IReadOnlyDictionary<string, ServicioCompra> serviciosPorId,
        IReadOnlyDictionary<int, int> asientosElegidos,
        DateTime ahoraUtc,
        bool aceptaParados,
        CancellationToken cancellationToken);
}
