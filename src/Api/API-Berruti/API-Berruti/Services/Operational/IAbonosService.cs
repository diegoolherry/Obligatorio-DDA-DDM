using API_Berruti.DTOs.Operational;

namespace API_Berruti.Services.Operational;

// Errores esperados: ArgumentException (400), KeyNotFoundException (404), AbonoConflictoException (409),
// UnauthorizedAccessException (identidad del pasajero inválida, 401).
public interface IAbonosService
{
    /// <summary>Itinerarios posibles entre dos paradas. KeyNotFoundException si no hay ninguno.</summary>
    Task<IReadOnlyList<OpcionItinerarioAbonoDto>> ListarOpcionesAsync(string? origenId, string? destinoId, CancellationToken cancellationToken = default);

    Task<AsignacionAbonosDto> AsignarAsync(AsignarAbonosRequestDto solicitud, CancellationToken cancellationToken = default);

    /// <summary>Crea un conjunto nuevo del mismo itinerario y mes que reemplaza al indicado; el saldo sobrante se pierde.</summary>
    Task<AsignacionAbonosDto> RenovarAsync(string asignacionId, RenovarAbonosRequestDto solicitud, CancellationToken cancellationToken = default);

    Task<AsignacionAbonosDto> SuspenderAsync(string asignacionId, CancellationToken cancellationToken = default);

    Task<AsignacionAbonosDto> ReactivarAsync(string asignacionId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AsignacionAbonosDto>> ListarDePasajeroAsync(string? correoPasajero, CancellationToken cancellationToken = default);

    Task<ListaAbonosPasajeroDto> ListarPropiosAsync(string identificadorPublico, CancellationToken cancellationToken = default);
}
