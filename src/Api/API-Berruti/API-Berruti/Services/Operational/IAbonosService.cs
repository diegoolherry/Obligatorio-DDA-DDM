using API_Berruti.DTOs.Operational;

namespace API_Berruti.Services.Operational;

// Errores esperados: ArgumentException (400), KeyNotFoundException (404), AbonoConflictoException (409),
// UnauthorizedAccessException (identidad del pasajero inválida, 401).
public interface IAbonosService
{
    /// <summary>Itinerarios posibles entre dos paradas según los servicios del mes «yyyy-MM» (actual o futuro). KeyNotFoundException si ese mes no tiene ninguno.</summary>
    Task<IReadOnlyList<OpcionItinerarioAbonoDto>> ListarOpcionesAsync(string? origenId, string? destinoId, string? mes, CancellationToken cancellationToken = default);

    Task<AsignacionAbonosDto> AsignarAsync(AsignarAbonosRequestDto solicitud, string actorIdentificadorPublico, CancellationToken cancellationToken = default);

    /// <summary>Crea un conjunto nuevo del mismo itinerario, en el mes y con las unidades indicados, que reemplaza al indicado; el saldo sobrante se pierde. Un conjunto suspendido no se renueva (409).</summary>
    Task<AsignacionAbonosDto> RenovarAsync(string asignacionId, RenovarAbonosRequestDto solicitud, string actorIdentificadorPublico, CancellationToken cancellationToken = default);

    Task<AsignacionAbonosDto> SuspenderAsync(string asignacionId, string actorIdentificadorPublico, CancellationToken cancellationToken = default);

    Task<AsignacionAbonosDto> ReactivarAsync(string asignacionId, string actorIdentificadorPublico, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AsignacionAbonosDto>> ListarDePasajeroAsync(string? correoPasajero, CancellationToken cancellationToken = default);

    Task<ListaAbonosPasajeroDto> ListarPropiosAsync(string identificadorPublico, CancellationToken cancellationToken = default);
}
