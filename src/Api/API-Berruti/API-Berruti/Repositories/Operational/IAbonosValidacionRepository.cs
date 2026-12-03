using API_Berruti.Models.Operational;

namespace API_Berruti.Repositories.Operational;

// MVP-006 T2b: lo que necesita el cobrador para validar un abono. Separado de IAbonosRepository (asignación y consulta).
public interface IAbonosValidacionRepository
{
    /// <summary>Par de paradas del tramo del servicio indicado; nulo si el servicio no existe.</summary>
    Task<ParDeTramo?> BuscarParDelServicioAsync(string servicioId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Descuento atómico de una unidad: una sola sentencia UPDATE (saldo = saldo - 1) que solo afecta al abono con ese
    /// código si su saldo es mayor que cero, su conjunto sigue vigente (no reemplazado) y sin suspender, <paramref name="hoyLocal"/>
    /// cae dentro de su mes y su par de paradas coincide con el del tramo (en cualquier sentido). Devuelve el abono ya
    /// descontado (lectura en la misma transacción, con el saldo de este escaneo) o nulo si no afectó ninguna fila; en ese caso no cambió nada.
    /// </summary>
    Task<AbonoRegistroValidacion?> DescontarAsync(string qrOpaco, ParDeTramo tramo, DateTime hoyLocal, CancellationToken cancellationToken = default);

    Task<AbonoRegistroValidacion?> BuscarPorQrAsync(string qrOpaco, CancellationToken cancellationToken = default);
}
