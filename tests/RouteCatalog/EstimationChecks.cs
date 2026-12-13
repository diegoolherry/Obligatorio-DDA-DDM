using API_Berruti.Data.Catalogo;
using API_Berruti.DTOs.Catalogo;
using API_Berruti.Models.Catalogo;
using API_Berruti.Models.Operational;
using API_Berruti.Services.Catalogo;

// FIN-017 T5 (S5 precios estimados, S6 horas intermedias estimadas).
internal static class EstimationChecks
{
    private static readonly DateOnly Lunes = new(2026, 11, 9);
    private static readonly DateOnly Domingo = new(2026, 11, 15);
    // FIN-017 L16: rutas sin ninguna hora intermedia publicada; usan una duración de referencia documentada (DuracionesReferencia).
    private static readonly string[] ConDuracionDeReferencia = ["OMB-RAD", "CON-RAD", "NP-AGR", "AGR-NP"];
    private static readonly string[] Estimables = ["NP-CAR", "NP-CAR-P", "CAR-NP", "CAR-NP-P"];

    private static GenerarServiciosDto Rango(DateOnly desde, DateOnly hasta) => new() { Desde = desde, Hasta = hasta };

    public static async Task RunAsync(string json, Action<bool, string> check)
    {
        var archivo = HorariosPublicados.Leer(json);
        var sembrado = Catalog.Build(json);
        var datos = Catalog.Data(sembrado);
        var rutas = sembrado.Rutas.ToDictionary(r => r.Clave);
        var nombres = sembrado.ParadasNuevas.ToDictionary(p => p.Id, p => p.Nombre);
        TimeSpan T(string hhmm) => TimeSpan.ParseExact(hhmm, @"hh\:mm", null);
        List<HoraSalida> HorasDe(SalidaCatalogo s) => sembrado.Horas.Where(h => h.SalidaId == s.Id).OrderBy(h => h.Orden).ToList();
        SalidaCatalogo Salida(string ruta, int indice) => sembrado.Salidas.Where(s => s.RutaId == rutas[ruta].Id).ElementAt(indice);

        // S6: las horas publicadas se conservan idénticas y sin marca; solo las ausentes se estiman.
        var publicadasOk = true;
        foreach (var rutaJson in archivo.Bloques!.SelectMany(b => b.Rutas!))
            foreach (var (salidaJson, i) in rutaJson.Salidas!.Select((s, i) => (s, i)))
            {
                var guardadas = HorasDe(Salida(rutaJson.Clave, i));
                var publicadas = salidaJson.Horas!.Select((h, k) => (Orden: k + 1, Hora: h)).Where(x => x.Hora is not null).ToList();
                publicadasOk &= guardadas.Where(h => !h.Estimada).Select(h => (h.Orden, h.Hora)).SequenceEqual(publicadas.Select(x => (x.Orden, T(x.Hora!))));
                publicadasOk &= guardadas.Where(h => h.Estimada).All(h => publicadas.All(x => x.Orden != h.Orden));
            }
        check(publicadasOk, "published hours are kept exactly and never flagged; only absent hours are estimated");
        check(sembrado.Horas.Count(h => !h.Estimada) == archivo.Bloques!.SelectMany(b => b.Rutas!).SelectMany(r => r.Salidas!).Sum(s => s.Horas!.Count(h => h is not null)),
            "the number of published hours equals the transcription's");

        // Rutas con horas intermedias estimables: crecientes, completas y marcadas.
        var completasOk = true;
        var marcadasOk = true;
        foreach (var clave in Estimables)
            foreach (var salida in sembrado.Salidas.Where(s => s.RutaId == rutas[clave].Id))
            {
                var horas = HorasDe(salida);
                var paradas = sembrado.ParadasRuta.Count(p => p.RutaId == rutas[clave].Id);
                completasOk &= horas.Select(h => h.Orden).SequenceEqual(Enumerable.Range(1, paradas));
                completasOk &= horas.Zip(horas.Skip(1)).All(par => par.Second.Hora > par.First.Hora);
                completasOk &= horas.All(h => h.Hora < TimeSpan.FromDays(1));
                marcadasOk &= !horas[0].Estimada && horas.Skip(1).All(h => h.Estimada);
            }
        check(completasOk, "hourless routes NP-CAR, NP-CAR-P, CAR-NP and CAR-NP-P get an increasing hour at every stop");
        check(marcadasOk, "every estimated hour is flagged and the published departure is not");

        // Valores: mediana (inferior) de los minutos publicados entre las mismas dos paradas consecutivas.
        check(HorasDe(Salida("NP-CAR", 0)).Select(h => h.Hora).SequenceEqual([T("05:20"), T("05:55")]), "NP-CAR 05:20 → Carmelo 05:55 (median published Nueva Palmira→Carmelo is 35 min)");
        check(HorasDe(Salida("CAR-NP", 0)).Select(h => h.Hora).SequenceEqual([T("06:00"), T("06:30")]), "CAR-NP 06:00 → Nueva Palmira 06:30 (median published Carmelo→Nueva Palmira is 30 min)");
        check(HorasDe(Salida("NP-COL-P", 0)).Select(h => (h.Orden, h.Hora, h.Estimada)).SequenceEqual(
            [(1, T("07:45"), false), (2, T("08:00"), true), (3, T("08:15"), false), (4, T("08:50"), false), (5, T("09:35"), false)]),
            "Polancos inside a published span splits that span evenly (07:45–08:15 → 08:00)");
        check(HorasDe(Salida("COL-NP-P", 0)).Select(h => (h.Orden, h.Hora, h.Estimada)).SequenceEqual(
            [(1, T("14:00"), false), (2, T("14:45"), false), (3, T("15:25"), false), (4, T("15:43"), true), (5, T("16:00"), false)]),
            "an odd span rounds the first part up (35 min → 18 + 17)");
        check(HorasDe(Salida("NP-CAR-P", 0)).Select(h => h.Hora).SequenceEqual([T("07:45"), T("08:00"), T("08:15")])
            && HorasDe(Salida("CAR-NP-P", 0)).Select(h => h.Hora).SequenceEqual([T("15:25"), T("15:43"), T("16:00")]),
            "Polancos variants reuse the interpolated Polancos segments and match the published trip");

        // FIN-017 L16: las 4 rutas sin horas usan duraciones de referencia explícitas (primera → última parada), marcadas como estimadas.
        check(sembrado.RutasSinReferencia.Count == 0, "no catalog route is left without estimated hours");
        check(DuracionesReferencia.Minutos.OrderBy(d => d.Key).SequenceEqual(new Dictionary<string, int> { ["AGR-NP"] = 30, ["CON-RAD"] = 10, ["NP-AGR"] = 30, ["OMB-RAD"] = 30 }.OrderBy(d => d.Key)),
            "the reference durations are Ombúes→Radial 30, Conchillas→Radial 10, Nueva Palmira↔Agraciada 30 minutes");
        var duracionOk = true;
        foreach (var (clave, minutosRef) in DuracionesReferencia.Minutos)
            foreach (var salida in sembrado.Salidas.Where(s => s.RutaId == rutas[clave].Id))
            {
                var horas = HorasDe(salida);
                duracionOk &= horas.Count == 2 && !horas[0].Estimada && horas[1].Estimada && (int)(horas[1].Hora - horas[0].Hora).TotalMinutes == minutosRef;
            }
        check(duracionOk, "the four routes get a flagged last-stop hour exactly the reference duration after the published departure");
        check(HorasDe(Salida("OMB-RAD", 0)).Select(h => h.Hora).SequenceEqual([T("05:20"), T("05:50")]) && HorasDe(Salida("CON-RAD", 0)).Select(h => h.Hora).SequenceEqual([T("06:00"), T("06:10")]),
            "Ombúes 05:20 → Radial 05:50 and Conchillas 06:00 → Radial 06:10");
        check(ConDuracionDeReferencia.All(clave => rutas.ContainsKey(clave)) && DuracionesReferencia.Minutos.Keys.All(rutas.ContainsKey), "every reference duration belongs to a catalog route");
        check(archivo.Bloques!.SelectMany(b => b.Rutas!).Where(r => DuracionesReferencia.Minutos.ContainsKey(r.Clave)).SelectMany(r => r.Salidas!).All(s => s.Horas!.Count(h => h is not null) == 1),
            "the source transcription of those routes is untouched: only the first hour is published");

        // Catálogo expuesto: Estimada visible para los clientes.
        var vista = await new CatalogoService(new MemoryCatalogoRepository(datos)).ObtenerAsync();
        var vistaRutas = vista.Bloques.SelectMany(b => b.Rutas).ToDictionary(r => r.Clave);
        // FIN-037: NP-CAR 21:10 no es absorbida (conserva su hora estimada); las absorbidas muestran las horas de su portadora (SharedDepartureChecks).
        check(vistaRutas["NP-CAR"].Salidas.Single(s => s.Horas[0].Hora == new TimeOnly(21, 10) && s.Dias == DiasOperacion.LunesAViernes).Horas is [{ Estimada: false }, { Estimada: true }] && vistaRutas["NP-COL"].Salidas[0].Horas.All(h => !h.Estimada),
            "the catalog view flags estimated hours and only those");
        // S7: la extensión 21/12–31/12 del bloque Palmira–Colonia se rotula como no verificada en la vista pública.
        var vistaBloques = vista.Bloques.ToDictionary(b => b.Clave);
        check(vistaBloques["NP-COL"].NotaVigencia?.Contains("no verificada") == true && vistaBloques.Where(b => b.Key != "NP-COL").All(b => b.Value.NotaVigencia is null),
            "the public catalog flags only the Palmira–Colonia extension to 31/12 as unverified (notaVigencia)");
        var bloqueEditado = datos.Bloques.Single(b => b.Clave == "NP-COL");
        var hastaOriginal = bloqueEditado.VigenteHasta;
        bloqueEditado.VigenteHasta = new DateTime(2026, 12, 20);
        var editada = await new CatalogoService(new MemoryCatalogoRepository(datos)).ObtenerAsync();
        bloqueEditado.VigenteHasta = hastaOriginal;
        check(editada.Bloques.Single(b => b.Clave == "NP-COL").NotaVigencia is null, "the note disappears when an administrator changes the block validity so it no longer matches the extension");

        await EstimatorUnitChecksAsync(check);

        // Generación: todas las rutas del catálogo generan pares.
        var repo = new MemoryGeneracionRepository();
        var service = new GeneracionServiciosService(new MemoryCatalogoRepository(datos), repo);
        var resultado = await service.GenerarAsync(Rango(Lunes, Domingo));
        var claveDe = datos.Salidas.ToDictionary(s => s.Id, s => datos.Rutas.Single(r => r.Id == s.RutaId).Clave);
        var conPares = repo.Servicios.Select(s => claveDe[s.SalidaCatalogoId!]).ToHashSet();
        // FIN-017 T11: una ruta cuyas salidas son todas el mismo ómnibus que las de otra (NP-CAR-P) vende sus pares desde esa otra ruta.
        var compartidas = API_Berruti.Data.Catalogo.SalidasCompartidas.Resolver(datos.Rutas, datos.Salidas, datos.Horas);
        foreach (var ruta in datos.Rutas)
            if (!conPares.Contains(ruta.Clave) && datos.Salidas.Where(s => s.RutaId == ruta.Id).All(s => compartidas.ContainsKey(s.Id) && conPares.Contains(claveDe[compartidas[s.Id]])))
                conPares.Add(ruta.Clave);
        check(Estimables.All(conPares.Contains), "NP-CAR, NP-CAR-P, CAR-NP and CAR-NP-P now generate pairs");
        check(ConDuracionDeReferencia.All(conPares.Contains), "the four routes with reference durations now generate pairs");
        check(datos.Rutas.All(r => conPares.Contains(r.Clave)), "every catalog route generates pairs");
        check(resultado.RutasSinHorasCompletas.Count == 0, "the generation result reports no route with stops lacking hours");
        var polancosServicios = repo.Servicios.Where(s => claveDe[s.SalidaCatalogoId!] == "NP-COL-P").ToList();
        var porNombre = repo.Tramos.ToDictionary(t => t.Id, t => (nombres[t.OrigenId], nombres[t.DestinoId]));
        check(polancosServicios.Select(s => porNombre[s.TramoId]).ToHashSet().IsSupersetOf(
            [("Nueva Palmira", "Polancos"), ("Nueva Palmira", "Carmelo"), ("Polancos", "Carmelo")]), "NP-CAR-P sells all three stop pairs (from its carrier NP-COL-P, the same bus)");
        check(repo.Servicios.All(s => s.Llegada > s.Salida), "estimated pairs arrive after they depart");

        // S5: una tarifa estimada por tramo generado, proporcional a los minutos con la tasa de las dos tarifas demo.
        check(TarifasEstimadas.Importe(30) == 100m && TarifasEstimadas.Importe(75) == 250m, "the per-minute rate reproduces both demo tarifas (100 UYU/30 min, 250 UYU/75 min)");
        check(TarifasEstimadas.Importe(35) == 117m && TarifasEstimadas.Importe(1) == 3m && TarifasEstimadas.Importe(0) == 1m, "amounts are whole pesos rounded half away from zero, never below 1");
        check(TarifasEstimadas.MinutosDelTramo([30, 35, 35, 40]) == 35 && TarifasEstimadas.MinutosDelTramo([30, 40]) == 30 && TarifasEstimadas.MinutosDelTramo([42]) == 42,
            "a tramo shared by routes with different durations uses the lower median");

        var usados = repo.Servicios.Select(s => s.TramoId).ToHashSet();
        check(repo.Tarifas.Count == usados.Count && repo.Tarifas.Select(t => t.TramoId).ToHashSet().SetEquals(usados) && repo.Tarifas.All(t => t.Estimada),
            "exactly one estimated tarifa per generated tramo");
        check(repo.Tarifas.All(t => t.VigenteDesde == Lunes.ToDateTime(TimeOnly.MinValue) && t.VigenteHasta == new DateTime(2026, 12, 31)),
            "tarifas are valid from the generation start through 31/12/2026");
        check(resultado.TarifasCreadas == repo.Tarifas.Count && resultado.TarifasConservadas == 0, "the result counts created tarifas");
        check(repo.Tarifas.All(t => t.Importe > 0 && t.Importe == decimal.Truncate(t.Importe)), "tarifas are positive whole pesos");

        // Los minutos de cada tramo se calculan sobre todo el catálogo, no sobre el rango generado.
        var minutos = new Dictionary<(string, string), List<int>>();
        foreach (var salida in datos.Salidas)
        {
            var horas = HorasDe(salida);
            var paradas = datos.ParadasRuta.Where(p => p.RutaId == salida.RutaId).ToDictionary(p => p.Orden, p => p.ParadaId);
            for (var i = 0; i < horas.Count; i++)
                for (var j = i + 1; j < horas.Count; j++)
                {
                    var clave = (paradas[horas[i].Orden], paradas[horas[j].Orden]);
                    if (clave.Item1 == clave.Item2) continue;
                    if (!minutos.TryGetValue(clave, out var lista)) minutos[clave] = lista = [];
                    lista.Add((int)(horas[j].Hora - horas[i].Hora).TotalMinutes);
                }
        }
        decimal Esperado((string, string) clave)
        {
            var ordenados = minutos[clave].Order().ToList();
            return Math.Max(1m, Math.Round(ordenados[(ordenados.Count - 1) / 2] * 350m / 105m, 0, MidpointRounding.AwayFromZero));
        }
        check(repo.Tarifas.All(t => t.Importe == Esperado((repo.Tramos.Single(x => x.Id == t.TramoId).OrigenId, repo.Tramos.Single(x => x.Id == t.TramoId).DestinoId))),
            "each tarifa is round(lower-median minutes × 350/105), at least 1");
        var paradaId = sembrado.ParadasNuevas.ToDictionary(p => p.Nombre, p => p.Id);
        decimal Precio(string origen, string destino) => repo.Tarifas.Single(t => repo.Tramos.Single(x => x.Id == t.TramoId) is var x && x.OrigenId == paradaId[origen] && x.DestinoId == paradaId[destino]).Importe;
        check(Precio("Nueva Palmira", "Carmelo") == 117m && Precio("Radial de Conchillas", "Colonia") == 150m,
            "Nueva Palmira→Carmelo (35 min) costs 117 and Radial→Colonia (45 min) costs 150");
        check(Precio("Ombúes", "Radial de Conchillas") == 100m && Precio("Conchillas", "Radial de Conchillas") == 33m && Precio("Nueva Palmira", "Agraciada") == 100m && Precio("Agraciada", "Nueva Palmira") == 100m,
            "reference-duration tramos cost 100 (30 min), 33 (10 min), 100 and 100");
        check(Precio("Nueva Palmira", "Colonia") > Precio("Nueva Palmira", "Radial de Conchillas") && Precio("Nueva Palmira", "Radial de Conchillas") > Precio("Nueva Palmira", "Carmelo"),
            "a longer trip along the same route costs more");

        // Idempotencia: repetir no duplica; ampliar el rango hacia atrás solo cubre los días que faltan.
        var tarifasAntes = repo.Tarifas.Count;
        var repetido = await service.GenerarAsync(Rango(Lunes, Domingo));
        check(repetido.TarifasCreadas == 0 && repo.Tarifas.Count == tarifasAntes, "repeating the generation creates no tarifa");
        var interior = await service.GenerarAsync(Rango(Lunes.AddDays(2), Domingo));
        check(interior.TarifasCreadas == 0 && repo.Tarifas.Count == tarifasAntes, "a range already covered creates no tarifa");
        var atras = await service.GenerarAsync(Rango(Lunes.AddDays(-7), Lunes.AddDays(-1)));
        var nuevas = repo.Tarifas.Skip(tarifasAntes).ToList();
        check(atras.TarifasCreadas == nuevas.Count && nuevas.Count > 0 && nuevas.All(t => t.VigenteDesde == new DateTime(2026, 11, 2) && t.VigenteHasta == new DateTime(2026, 11, 8) && t.Estimada),
            "extending the range backwards adds only the uncovered days");
        check(repo.Tarifas.GroupBy(t => t.TramoId).All(g => g.Count() <= 2), "no tramo accumulates redundant tarifas");

        // Una tarifa no estimada se conserva: no se pisa ni se superpone.
        var conPublicada = new MemoryGeneracionRepository();
        var colonia = new Tramo { OrigenId = paradaId["Nueva Palmira"], DestinoId = paradaId["Colonia"] };
        var otra = new Tramo { OrigenId = paradaId["Nueva Palmira"], DestinoId = paradaId["Carmelo"] };
        conPublicada.Tramos.AddRange([colonia, otra]);
        var cargada = new Tarifa { TramoId = colonia.Id, Importe = 999m, VigenteDesde = new DateTime(2026, 1, 1), VigenteHasta = new DateTime(2026, 12, 31) };
        var vencida = new Tarifa { TramoId = otra.Id, Importe = 5m, VigenteDesde = new DateTime(2025, 1, 1), VigenteHasta = new DateTime(2025, 12, 31) };
        conPublicada.Tarifas.AddRange([cargada, vencida]);
        var rConservada = await new GeneracionServiciosService(new MemoryCatalogoRepository(datos), conPublicada).GenerarAsync(Rango(Lunes, Domingo));
        check(conPublicada.Tarifas.Contains(cargada) && cargada.Importe == 999m && !cargada.Estimada && conPublicada.Tarifas.Count(t => t.TramoId == colonia.Id) == 1,
            "an existing non-estimated tarifa is preserved and gets no estimated companion");
        check(rConservada.TarifasConservadas >= 1 && conPublicada.Tarifas.Count(t => t.TramoId == otra.Id && t.Estimada) == 1,
            "a non-estimated tarifa that does not cover the range does not block the estimate");
        check(vencida.Importe == 5m && !vencida.Estimada, "an expired non-estimated tarifa is untouched");

        // Un día sin servicio no crea tarifas.
        var sinPares = new MemoryGeneracionRepository();
        await new GeneracionServiciosService(new MemoryCatalogoRepository(datos), sinPares).GenerarAsync(Rango(new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 1)));
        check(sinPares.Tarifas.Count == 0, "a no-service day creates no tarifas");
    }

    private static Task EstimatorUnitChecksAsync(Action<bool, string> check)
    {
        // Catálogo mínimo: A→B→C. La ruta de referencia R publica A→B (20 min) y B→C (30 min); la ruta X solo publica la salida de A.
        static TimeSpan H(int h, int m) => new(h, m, 0);
        var a = new Parada { Nombre = "A" }; var b = new Parada { Nombre = "B" }; var c = new Parada { Nombre = "C" }; var d = new Parada { Nombre = "D" };
        RutaCatalogo Ruta(string clave) => new() { Clave = clave, Familia = "f", Nombre = clave, BloqueId = "b" };
        var referencia = Ruta("R"); var sinHoras = Ruta("X"); var sinRef = Ruta("Y"); var noche = Ruta("N"); var puente = Ruta("Z");
        var rutas = new[] { referencia, sinHoras, sinRef, noche, puente };
        List<ParadaRuta> Paradas(RutaCatalogo r, params Parada[] ps) => ps.Select((p, i) => new ParadaRuta { RutaId = r.Id, Orden = i + 1, ParadaId = p.Id }).ToList();
        var paradasRuta = new[]
        {
            Paradas(referencia, a, b, c), Paradas(sinHoras, a, b, c), Paradas(sinRef, a, d), Paradas(noche, a, b, c), Paradas(puente, a, b, c)
        }.SelectMany(x => x).ToList();
        SalidaCatalogo S(RutaCatalogo r) => new() { RutaId = r.Id, Dias = DiasOperacion.LunesAViernes };
        var sR = S(referencia); var sX = S(sinHoras); var sY = S(sinRef); var sN = S(noche); var sZ = S(puente);
        var horas = new List<HoraSalida>
        {
            new() { SalidaId = sR.Id, Orden = 1, Hora = H(8, 0) }, new() { SalidaId = sR.Id, Orden = 2, Hora = H(8, 20) }, new() { SalidaId = sR.Id, Orden = 3, Hora = H(8, 50) },
            new() { SalidaId = sX.Id, Orden = 1, Hora = H(10, 0) },
            new() { SalidaId = sY.Id, Orden = 1, Hora = H(10, 0) },
            new() { SalidaId = sN.Id, Orden = 1, Hora = H(23, 45) },
            new() { SalidaId = sZ.Id, Orden = 1, Hora = H(12, 0) }, new() { SalidaId = sZ.Id, Orden = 3, Hora = H(12, 50) }
        };
        var antes = horas.Select(h => (h.SalidaId, h.Orden, h.Hora)).ToList();
        var resultado = EstimadorHoras.Estimar(rutas, paradasRuta, [sR, sX, sY, sN, sZ], horas);
        var deX = resultado.Horas.Where(h => h.SalidaId == sX.Id).OrderBy(h => h.Orden).ToList();
        check(deX.Select(h => (h.Orden, h.Hora, h.Estimada)).SequenceEqual([(2, H(10, 20), true), (3, H(10, 50), true)]),
            "estimator: each missing hour follows the previous one by the observed minutes of that segment");
        check(resultado.Horas.Where(h => h.SalidaId == sZ.Id).Select(h => (h.Orden, h.Hora, h.Estimada)).SequenceEqual([(2, H(12, 20), true)]),
            "estimator: a span with published segments on other routes is split in proportion to them (20 and 30 min → 12:20 of a 50 min span)");
        check(resultado.RutasSinReferencia.Contains("Y") && resultado.Horas.All(h => h.SalidaId != sY.Id), "estimator: a route with no reference is reported and gets no invented hour");
        check(resultado.RutasSinReferencia.Contains("N") && resultado.Horas.All(h => h.SalidaId != sN.Id), "estimator: an estimate that would cross midnight is reported, not stored");
        check(!resultado.RutasSinReferencia.Contains("X") && !resultado.RutasSinReferencia.Contains("R"), "estimator: complete and estimable routes are not reported");
        check(horas.Select(h => (h.SalidaId, h.Orden, h.Hora)).SequenceEqual(antes) && resultado.Horas.All(n => horas.All(h => h.SalidaId != n.SalidaId || h.Orden != n.Orden)),
            "estimator: published hours are never modified or duplicated");
        // Duración de referencia: solo para la ruta indicada, repartida en las paradas intermedias con la misma regla.
        var duraciones = new Dictionary<string, int> { ["Y"] = 25, ["N"] = 20 };
        var conDuracion = EstimadorHoras.Estimar(rutas, paradasRuta, [sR, sX, sY, sN, sZ], horas, duraciones);
        check(conDuracion.Horas.Where(h => h.SalidaId == sY.Id).Select(h => (h.Orden, h.Hora, h.Estimada)).SequenceEqual([(2, H(10, 25), true)]) && !conDuracion.RutasSinReferencia.Contains("Y"),
            "estimator: a route with a reference duration gets its last stop hour, flagged");
        check(conDuracion.RutasSinReferencia.Contains("N") && conDuracion.Horas.All(h => h.SalidaId != sN.Id), "estimator: a reference duration that crosses midnight is reported, not stored");
        var larga = EstimadorHoras.Estimar(rutas, paradasRuta, [sR, sX, sY, sN, sZ], horas, new Dictionary<string, int> { ["X"] = 100 });
        check(larga.Horas.Where(h => h.SalidaId == sX.Id).Select(h => (h.Orden, h.Hora)).SequenceEqual([(2, H(10, 40)), (3, H(11, 40))]),
            "estimator: intermediate stops of a reference duration are split in proportion to the published segments (20/30 of 100 min)");
        var sinDuracion = EstimadorHoras.Estimar(rutas, paradasRuta, [sR, sX, sY, sN, sZ], horas, new Dictionary<string, int> { ["Y"] = 0 });
        check(sinDuracion.RutasSinReferencia.Contains("Y") && sinDuracion.Horas.All(h => h.SalidaId != sY.Id), "estimator: a non-positive reference duration is ignored and the route reported");
        var otraVez = EstimadorHoras.Estimar(rutas, paradasRuta, [sR, sX, sY, sN, sZ], [.. horas, .. resultado.Horas]);
        check(otraVez.Horas.Count == 0, "estimator: running it again over its own output adds nothing");
        return Task.CompletedTask;
    }
}
