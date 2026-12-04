using API_Berruti.Models.Catalogo;

namespace API_Berruti.Data.Catalogo;

public sealed class ResultadoEstimacion
{
    // Horas nuevas, todas con Estimada = true. Nunca repiten ni reemplazan una hora ya publicada.
    public List<HoraSalida> Horas { get; } = [];
    // Claves de las rutas que no se pudieron completar: no se les crea ninguna hora (todo o nada por ruta).
    public List<string> RutasSinReferencia { get; } = [];
}

// FIN-017 S6: estima, de forma determinista y solo desde datos publicados, las horas que el horario no informa.
// Es una excepción del equipo al «no infieren» de FIN-001 (docs/explanation/data-model.md). No inventa: si una ruta
// no tiene referencia, se informa y queda sin horas. Reglas, en este orden:
//  0. Duración de referencia declarada para la ruta (DuracionesReferencia): la hora de su última parada es la de la primera más esa
//     duración y se marca estimada; sus paradas intermedias (si hay) se reparten con la regla 2.
//  1. Referencia R(A→B): minutos entre dos paradas consecutivas A y B con hora en ambas, mediana inferior de todas las
//     salidas del catálogo (misma dirección; no se usa la dirección contraria).
//  2. Tramo con hora publicada antes y después (p. ej. Polancos entre Nueva Palmira y Carmelo): el tiempo publicado se
//     reparte entre sus segmentos en proporción a R; si algún segmento no tiene R, en partes iguales. Redondea al minuto
//     hacia arriba en la mitad (el primer segmento recibe el minuto sobrante).
//  3. Paradas finales sin hora: cada una se calcula sumando R(anterior→parada) a la hora de la parada anterior
//     (publicada o ya estimada). R se recalcula incluyendo las horas del paso 2.
// Una ruta con cualquier salida que no pueda completarse (sin R, un segmento de 0 minutos o una hora que pasaría de
// medianoche) se informa y no recibe ninguna hora estimada.
// FIN-017 S6 (L16): duración de referencia, en minutos de la primera a la última parada, de las rutas que el horario publica
// solo con la hora de salida y que no tienen ninguna otra hora de referencia. Son decisiones del equipo (Diego: «Usar el demo
// para Ombúes→Radial y que vos estimes el resto»), aproximaciones de la distancia por ruta, no datos publicados: por eso viven
// acá y no en la transcripción JSON, y las horas que generan quedan marcadas como estimadas.
public static class DuracionesReferencia
{
    public static IReadOnlyDictionary<string, int> Minutos { get; } = new Dictionary<string, int>
    {
        ["OMB-RAD"] = 30, // igual que el servicio demo Ombúes → Radial de Conchillas (08:00–08:30)
        ["CON-RAD"] = 10, // estimación del equipo: tramo corto Conchillas → Radial de Conchillas
        ["NP-AGR"] = 30,  // estimación del equipo: Nueva Palmira → Agraciada
        ["AGR-NP"] = 30   // estimación del equipo: Agraciada → Nueva Palmira
    };
}

public static class EstimadorHoras
{
    public static ResultadoEstimacion Estimar(
        IReadOnlyList<RutaCatalogo> rutas, IReadOnlyList<ParadaRuta> paradasRuta, IReadOnlyList<SalidaCatalogo> salidas, IReadOnlyList<HoraSalida> horas,
        IReadOnlyDictionary<string, int>? duracionesReferencia = null)
    {
        var resultado = new ResultadoEstimacion();
        var paradasDe = paradasRuta.GroupBy(p => p.RutaId).ToDictionary(g => g.Key, g => g.ToDictionary(p => p.Orden, p => p.ParadaId));
        var publicadas = horas.GroupBy(h => h.SalidaId).ToDictionary(g => g.Key, g => g.ToDictionary(h => h.Orden, h => h.Hora));
        var salidasPorRuta = salidas.ToLookup(s => s.RutaId);
        var conHoras = salidas.Where(s => publicadas.ContainsKey(s.Id)).ToList();

        var trabajo = publicadas.ToDictionary(p => p.Key, p => new SortedDictionary<int, TimeSpan>(p.Value));
        var estimadas = new Dictionary<string, SortedDictionary<int, TimeSpan>>();
        var fallidas = new HashSet<string>();

        // Paso 0: duración de referencia explícita (primera → última parada) para las rutas que la declaran. Solo aplica a la salida
        // que publica la primera parada y no la última; la hora de la última parada se estima y los pasos siguientes reparten las intermedias.
        foreach (var ruta in rutas)
        {
            if (duracionesReferencia is null || !duracionesReferencia.TryGetValue(ruta.Clave, out var duracion)) continue;
            var paradas = paradasDe.GetValueOrDefault(ruta.Id) ?? [];
            if (paradas.Count < 2) continue;
            var ultimaParada = paradas.Keys.Max();
            foreach (var salida in salidasPorRuta[ruta.Id].Where(s => trabajo.TryGetValue(s.Id, out var h) && h.ContainsKey(1) && !h.ContainsKey(ultimaParada)))
            {
                var hora = trabajo[salida.Id][1] + TimeSpan.FromMinutes(duracion);
                if (duracion <= 0 || hora >= TimeSpan.FromDays(1)) { fallidas.Add(ruta.Id); break; }
                trabajo[salida.Id][ultimaParada] = hora;
                Agregar(estimadas, salida.Id, ultimaParada, hora);
            }
        }

        // Paso 2: interpolación dentro de un tramo publicado, con R calculada solo de horas publicadas.
        var referenciaPublicada = Referencias(conHoras, paradasDe, trabajo);
        foreach (var ruta in rutas)
            foreach (var salida in salidasPorRuta[ruta.Id].Where(s => trabajo.ContainsKey(s.Id)))
            {
                if (fallidas.Contains(ruta.Id)) break;
                var paradas = paradasDe.GetValueOrDefault(ruta.Id) ?? [];
                var ordenes = trabajo[salida.Id].Keys.ToList();
                for (var k = 0; k + 1 < ordenes.Count; k++)
                {
                    var (a, b) = (ordenes[k], ordenes[k + 1]);
                    if (b == a + 1) continue;
                    var total = (int)(trabajo[salida.Id][b] - trabajo[salida.Id][a]).TotalMinutes;
                    var segmentos = Enumerable.Range(a, b - a).Select(o => (paradas[o], paradas[o + 1])).ToList();
                    var pesos = segmentos.All(referenciaPublicada.ContainsKey) ? segmentos.Select(s => referenciaPublicada[s]).ToList() : segmentos.Select(_ => 1).ToList();
                    var cortes = Repartir(total, pesos);
                    if (cortes is null) { fallidas.Add(ruta.Id); break; }
                    foreach (var (corte, i) in cortes.Select((c, i) => (c, i)))
                        Agregar(estimadas, salida.Id, a + 1 + i, trabajo[salida.Id][a] + TimeSpan.FromMinutes(corte));
                }
            }
        var rutaDeSalida = salidas.ToDictionary(s => s.Id, s => s.RutaId);
        foreach (var (salidaId, lista) in estimadas.Where(e => !fallidas.Contains(rutaDeSalida[e.Key])))
            foreach (var (orden, hora) in lista)
                trabajo[salidaId][orden] = hora;

        // Paso 3: paradas finales sin hora, con R recalculada incluyendo el paso 2.
        var referencia = Referencias(conHoras, paradasDe, trabajo);
        foreach (var ruta in rutas)
        {
            if (fallidas.Contains(ruta.Id)) continue;
            var paradas = paradasDe.GetValueOrDefault(ruta.Id) ?? [];
            var ultima = paradas.Count == 0 ? 0 : paradas.Keys.Max();
            foreach (var salida in salidasPorRuta[ruta.Id].Where(s => trabajo.ContainsKey(s.Id)))
            {
                var actual = trabajo[salida.Id];
                for (var orden = actual.Keys.Max() + 1; orden <= ultima && !fallidas.Contains(ruta.Id); orden++)
                {
                    if (!referencia.TryGetValue((paradas[orden - 1], paradas[orden]), out var minutos)) { fallidas.Add(ruta.Id); break; }
                    var hora = actual[orden - 1] + TimeSpan.FromMinutes(minutos);
                    if (hora >= TimeSpan.FromDays(1)) { fallidas.Add(ruta.Id); break; }
                    Agregar(estimadas, salida.Id, orden, hora);
                    actual[orden] = hora;
                }
            }
        }

        resultado.RutasSinReferencia.AddRange(rutas.Where(r => fallidas.Contains(r.Id)).Select(r => r.Clave));
        foreach (var salida in salidas.Where(s => !fallidas.Contains(s.RutaId) && estimadas.ContainsKey(s.Id)))
            foreach (var (orden, hora) in estimadas[salida.Id].Where(e => !publicadas[salida.Id].ContainsKey(e.Key)))
                resultado.Horas.Add(new HoraSalida { SalidaId = salida.Id, Orden = orden, Hora = hora, Estimada = true });
        return resultado;
    }

    // Mediana inferior: con una cantidad par, el menor de los dos valores centrales (determinista y sin decimales).
    public static int MedianaInferior(IEnumerable<int> valores)
    {
        var ordenados = valores.Order().ToList();
        return ordenados[(ordenados.Count - 1) / 2];
    }

    private static Dictionary<(string Origen, string Destino), int> Referencias(
        IEnumerable<SalidaCatalogo> salidas, Dictionary<string, Dictionary<int, string>> paradasDe, Dictionary<string, SortedDictionary<int, TimeSpan>> horas)
    {
        var minutos = new Dictionary<(string, string), List<int>>();
        foreach (var salida in salidas)
        {
            var paradas = paradasDe.GetValueOrDefault(salida.RutaId);
            if (paradas is null) continue;
            var h = horas[salida.Id];
            foreach (var orden in h.Keys.Where(o => h.ContainsKey(o + 1) && paradas.ContainsKey(o) && paradas.ContainsKey(o + 1)))
            {
                var clave = (paradas[orden], paradas[orden + 1]);
                if (!minutos.TryGetValue(clave, out var lista)) minutos[clave] = lista = [];
                lista.Add((int)(h[orden + 1] - h[orden]).TotalMinutes);
            }
        }
        return minutos.ToDictionary(m => m.Key, m => MedianaInferior(m.Value));
    }

    // Cortes (en minutos desde la parada inicial) que separan `pesos.Count` segmentos de un tramo de `total` minutos.
    // Null si algún segmento quedaría sin al menos un minuto.
    private static List<int>? Repartir(int total, IReadOnlyList<int> pesos)
    {
        var suma = pesos.Sum();
        var cortes = new List<int>();
        var acumulado = 0;
        for (var i = 0; i < pesos.Count - 1; i++)
        {
            acumulado += pesos[i];
            cortes.Add((int)((2L * total * acumulado + suma) / (2L * suma)));
        }
        var previo = 0;
        foreach (var corte in cortes.Append(total))
        {
            if (corte <= previo) return null;
            previo = corte;
        }
        return cortes;
    }

    private static void Agregar(Dictionary<string, SortedDictionary<int, TimeSpan>> destino, string salidaId, int orden, TimeSpan hora)
    {
        if (!destino.TryGetValue(salidaId, out var lista)) destino[salidaId] = lista = [];
        lista[orden] = hora;
    }
}
