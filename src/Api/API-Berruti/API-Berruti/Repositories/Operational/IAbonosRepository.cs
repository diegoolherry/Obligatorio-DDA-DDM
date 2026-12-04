using API_Berruti.Models.Operational;

namespace API_Berruti.Repositories.Operational;

// Cuenta de un pasajero activo. El Id es interno y no sale por HTTP.
public sealed record PasajeroAbonos(string Id, string IdentificadorPublico, string Correo);

public sealed record AsignacionAbonosRegistro(AsignacionAbonos Asignacion, string CorreoPasajero, string IdentificadorPublicoPasajero, IReadOnlyList<Abono> Abonos);

public enum ResultadoReemplazo { Reemplazado, YaReemplazado, ItinerarioDuplicado }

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

    /// <summary>
    /// Guarda el conjunto y sus abonos juntos. Falso si el pasajero ya tiene un conjunto vigente de ese itinerario y mes
    /// (lo garantiza el índice único de la base, también ante escrituras simultáneas); no guarda nada.
    /// </summary>
    Task<bool> CrearAsync(AsignacionAbonos asignacion, IReadOnlyList<Abono> abonos, string actorIdentificadorPublico, string objetivoIdentificadorPublico, DateTime fechaUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// En una transacción: marca reemplazado el conjunto indicado (solo si seguía vigente y sin suspender) y guarda el nuevo.
    /// Sin cambios: YaReemplazado si otra operación lo reemplazó o suspendió; ItinerarioDuplicado si el itinerario y el mes
    /// del nuevo ya tienen un conjunto vigente (otro, no el que se reemplaza).
    /// </summary>
    Task<ResultadoReemplazo> ReemplazarAsync(string asignacionId, AsignacionAbonos nueva, IReadOnlyList<Abono> abonos, DateTime ahoraUtc, string actorIdentificadorPublico, string objetivoIdentificadorPublico, CancellationToken cancellationToken = default);

    /// <summary>Cambia la suspensión de un conjunto vigente. Falso, sin cambios, si ya no es vigente (lo reemplazaron).</summary>
    Task<bool> EstablecerSuspensionAsync(string asignacionId, bool suspendida, string actorIdentificadorPublico, string objetivoIdentificadorPublico, DateTime fechaUtc, CancellationToken cancellationToken = default);
}
