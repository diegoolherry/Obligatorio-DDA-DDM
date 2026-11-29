using API_Berruti.Models.Operational;

namespace API_Berruti.Repositories.Operational;

// Cuenta de un pasajero activo. El Id es interno y no sale por HTTP.
public sealed record PasajeroAbonos(string Id, string Correo);

public sealed record AsignacionAbonosRegistro(AsignacionAbonos Asignacion, string CorreoPasajero, IReadOnlyList<Abono> Abonos);

public interface IAbonosRepository
{
    /// <summary>Pasajero activo con ese correo exacto; nulo si no existe o su rol no es Pasajero.</summary>
    Task<PasajeroAbonos?> BuscarPasajeroPorCorreoAsync(string correo, CancellationToken cancellationToken = default);

    /// <summary>Pasajero activo con ese identificador público (el del token); nulo si no lo es.</summary>
    Task<PasajeroAbonos?> BuscarPasajeroPorIdentificadorPublicoAsync(string identificadorPublico, CancellationToken cancellationToken = default);

    Task<Dictionary<string, string>> NombresDeParadasAsync(IEnumerable<string> paradaIds, CancellationToken cancellationToken = default);

    /// <summary>Conjunto vigente (no reemplazado) del pasajero para ese itinerario y mes, si existe.</summary>
    Task<AsignacionAbonos?> BuscarVigenteAsync(string pasajeroId, string claveItinerario, DateTime primerDiaDelMes, CancellationToken cancellationToken = default);

    Task<AsignacionAbonosRegistro?> BuscarAsignacionAsync(string asignacionId, CancellationToken cancellationToken = default);

    /// <summary>Conjuntos vigentes (no reemplazados) del pasajero, con sus abonos.</summary>
    Task<IReadOnlyList<AsignacionAbonosRegistro>> ListarVigentesDePasajeroAsync(PasajeroAbonos pasajero, CancellationToken cancellationToken = default);

    /// <summary>Guarda el conjunto y sus abonos juntos. Falso si la clave única ya existe (otra asignación ganó); no guarda nada.</summary>
    Task<bool> CrearAsync(AsignacionAbonos asignacion, IReadOnlyList<Abono> abonos, CancellationToken cancellationToken = default);

    /// <summary>
    /// En una transacción: marca reemplazado el conjunto indicado (solo si seguía vigente) y guarda el nuevo.
    /// Falso, sin cambios, si ya estaba reemplazado o si la generación nueva ya existe.
    /// </summary>
    Task<bool> ReemplazarAsync(string asignacionId, AsignacionAbonos nueva, IReadOnlyList<Abono> abonos, DateTime ahoraUtc, CancellationToken cancellationToken = default);

    Task EstablecerSuspensionAsync(string asignacionId, bool suspendida, CancellationToken cancellationToken = default);
}
