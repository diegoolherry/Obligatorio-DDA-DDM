using API_Berruti.Models.Operational;

namespace API_Berruti.Services.Vehiculos;

// Asientos que hay que agregar o quitar del inventario de una salida al cambiar su vehículo.
public sealed record CambioInventario(IReadOnlyList<int> Agregar, IReadOnlyList<int> Quitar);

// El vehículo nuevo no tiene lugar para todos los asientos vendidos o retenidos de la salida (409).
public sealed class VehiculoIncompatibleException(string mensaje) : Exception(mensaje);

// FIN-002 S4: política de reasignación acordada por Diego (2026-12-03). Función pura: sin acceso a datos.
// El cambio se acepta solo si cada asiento usado existe en el plano nuevo; los números se conservan porque
// todos los planos numeran por fila de la misma forma. «Usados» incluye vendidos y cualquier retención,
// también las vencidas, que se conservan como historial (decisión L5 de odd/tasks/fin-002-vehiculos.md).
public static class ReasignacionVehiculo
{
    public static CambioInventario Planificar(string salidaId, IEnumerable<int> asientosActuales, IEnumerable<int> asientosUsados, Vehiculo nuevo)
    {
        var plano = PlanosAsientos.Construir(nuevo.CantidadAsientos).Select(a => a.Numero).ToHashSet();
        var fuera = asientosUsados.Where(n => !plano.Contains(n)).Distinct().Order().ToList();
        if (fuera.Count > 0)
            throw new VehiculoIncompatibleException(
                $"No se puede asignar {nuevo.Nombre} a la salida {salidaId}: los asientos {string.Join(", ", fuera)} " +
                "están vendidos o retenidos y no existen en su plano.");

        var actuales = asientosActuales.ToHashSet();
        return new CambioInventario(
            plano.Where(n => !actuales.Contains(n)).Order().ToList(),
            actuales.Where(n => !plano.Contains(n)).Order().ToList());
    }
}
