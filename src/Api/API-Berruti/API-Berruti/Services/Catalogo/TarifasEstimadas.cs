using API_Berruti.Data;
using API_Berruti.Data.Catalogo;
using API_Berruti.Models.Operational;

namespace API_Berruti.Services.Catalogo;

// FIN-017 S5: precio estimado de un tramo del catálogo, proporcional al tiempo de viaje programado («Proporcional al tiempo de
// viaje», «hace un estimativo, como base los que ya estan»). La base son las dos tarifas del escenario demo:
//   tasa = (100 + 250) UYU / (30 + 75) min = 350/105 = 10/3 UYU por minuto (ambas dan exactamente esa tasa por separado).
//   importe = max(1, round(minutos × tasa)) en pesos enteros, redondeando la mitad hacia arriba.
// Un tramo (origen, destino) es único para todas las rutas: si distintas salidas lo recorren en tiempos distintos se usa la
// mediana inferior de todos sus tiempos programados en el catálogo (EstimadorHoras.MedianaInferior), no el rango generado.
public static class TarifasEstimadas
{
    private static readonly (decimal Importe, int Minutos) Base = DesdeEscenarioDemo();

    // Importe estimado en pesos enteros para un tiempo de viaje: minutos × (importe base / minutos base).
    public static decimal Importe(int minutos) =>
        Math.Max(1m, Math.Round(minutos * Base.Importe / Base.Minutos, 0, MidpointRounding.AwayFromZero));

    public static int MinutosDelTramo(IEnumerable<int> minutos) => EstimadorHoras.MedianaInferior(minutos);

    // Tarifas estimadas que faltan para `tramos` en [desde, hasta]. Un tramo con una tarifa no estimada que se superpone a ese
    // período se conserva tal cual (se cuenta, no se pisa ni se le suma otra). Del resto se cubren solo los días que ninguna tarifa
    // estimada existente cubre ya, así repetir o ampliar el rango no duplica. Devuelve las tarifas nuevas y cuántos tramos se conservaron.
    public static (List<Tarifa> Nuevas, int Conservadas) Planificar(
        IEnumerable<Tramo> tramos, IReadOnlyDictionary<(string Origen, string Destino), List<int>> minutos,
        IReadOnlyList<Tarifa> existentes, DateTime desde, DateTime hasta)
    {
        var nuevas = new List<Tarifa>();
        var conservadas = 0;
        var porTramo = existentes.ToLookup(t => t.TramoId);
        desde = desde.Date;
        hasta = hasta.Date;
        foreach (var tramo in tramos.OrderBy(t => t.Id, StringComparer.Ordinal))
        {
            var actuales = porTramo[tramo.Id].ToList();
            if (actuales.Any(t => !t.Estimada && t.VigenteDesde.Date <= hasta && t.VigenteHasta.Date >= desde)) { conservadas++; continue; }
            var importe = Importe(MinutosDelTramo(minutos[(tramo.OrigenId, tramo.DestinoId)]));
            var cursor = desde;
            foreach (var t in actuales.Where(t => t.Estimada && t.VigenteDesde.Date <= hasta && t.VigenteHasta.Date >= desde).OrderBy(t => t.VigenteDesde))
            {
                if (t.VigenteDesde.Date > cursor) nuevas.Add(Nueva(tramo, importe, cursor, t.VigenteDesde.Date.AddDays(-1)));
                if (t.VigenteHasta.Date.AddDays(1) > cursor) cursor = t.VigenteHasta.Date.AddDays(1);
            }
            if (cursor <= hasta) nuevas.Add(Nueva(tramo, importe, cursor, hasta));
        }
        return (nuevas, conservadas);
    }

    private static Tarifa Nueva(Tramo tramo, decimal importe, DateTime desde, DateTime hasta) =>
        new() { TramoId = tramo.Id, Importe = importe, VigenteDesde = desde, VigenteHasta = hasta, Estimada = true };

    // Suma de importes y de duraciones programadas de los servicios demo que tienen tarifa.
    private static (decimal, int) DesdeEscenarioDemo()
    {
        var escenario = EscenarioOperativoDemo.Construir(DateTime.Today);
        var servicios = escenario.Servicios.ToDictionary(s => s.TramoId);
        var importe = escenario.Tarifas.Sum(t => t.Importe);
        var minutos = escenario.Tarifas.Sum(t => (int)(servicios[t.TramoId].Llegada - servicios[t.TramoId].Salida).TotalMinutes);
        return (importe, minutos);
    }
}
