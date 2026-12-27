using API_Berruti.DTOs.Operational;

namespace API_Berruti.Services.Operational;

// Asiento ocupado por un hold vigente o un ticket confirmado en el intervalo [OrdenEmbarque, OrdenDesembarque) de una salida.
public record OcupacionAsiento(string SalidaId, int NumeroAsiento, int OrdenEmbarque, int OrdenDesembarque);

public static class DisponibilidadAsientos
{
    // Un asiento está libre para [embarque, desembarque) si ninguna ocupación de la misma salida se superpone: a < d && c < b.
    public static IReadOnlyList<AsientoDisponibilidadDto> Calcular(
        string salidaId,
        IEnumerable<int> inventario,
        IEnumerable<OcupacionAsiento> ocupaciones,
        int embarque,
        int desembarque)
    {
        var ocupados = Ocupados(salidaId, ocupaciones, embarque, desembarque);
        return inventario.Distinct().OrderBy(numero => numero)
            .Select(numero => new AsientoDisponibilidadDto { Numero = numero, Disponible = !ocupados.Contains(numero) })
            .ToList();
    }

    // FIN-048: cuántos parados viajan en el segmento más cargado de [embarque, desembarque). Cada intervalo es un pasajero
    // parado; se cuenta por segmento entre paradas consecutivas, no la cantidad de ventas que se superponen.
    public static int PicoParados(IReadOnlyCollection<(int Embarque, int Desembarque)> parados, int embarque, int desembarque) =>
        Enumerable.Range(embarque, desembarque - embarque)
            .Max(segmento => parados.Count(p => p.Embarque <= segmento && segmento < p.Desembarque));

    public static HashSet<int> Ocupados(string salidaId, IEnumerable<OcupacionAsiento> ocupaciones, int embarque, int desembarque)
    {
        if (string.IsNullOrWhiteSpace(salidaId))
            throw new ArgumentException("La salida es obligatoria.", nameof(salidaId));
        if (embarque < 1 || embarque >= desembarque)
            throw new ArgumentException("El embarque debe ser anterior al desembarque.", nameof(embarque));
        return ocupaciones
            .Where(ocupacion => ocupacion.SalidaId == salidaId
                && ocupacion.OrdenEmbarque < desembarque && embarque < ocupacion.OrdenDesembarque)
            .Select(ocupacion => ocupacion.NumeroAsiento)
            .ToHashSet();
    }
}
