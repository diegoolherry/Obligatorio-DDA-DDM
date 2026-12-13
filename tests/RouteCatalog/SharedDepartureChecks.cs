using API_Berruti.Data.Catalogo;
using API_Berruti.DTOs.Catalogo;
using API_Berruti.Models.Catalogo;
using API_Berruti.Models.Operational;
using API_Berruti.Services.Catalogo;

// FIN-017 T11 (S1, S3, S4; Diego, L34: «Es el mismo ómnibus»): Nueva Palmira → Carmelo 05:20 y Nueva Palmira → Carmelo, por Polancos 07:45
// son los ómnibus de Nueva Palmira → Colonia 05:20 y 07:45. Se genera una sola Salida (un inventario de asientos de 46) por ómnibus real.
internal static class SharedDepartureChecks
{
    private static GenerarServiciosDto Dia(DateOnly d) => new() { Desde = d, Hasta = d };

    public static async Task RunAsync(string json, Action<bool, string> check)
    {
        var sembrado = Catalog.Build(json);
        var datos = Catalog.Data(sembrado);
        var paradaIds = sembrado.ParadasNuevas.ToDictionary(p => p.Nombre, p => p.Id);
        var nombres = sembrado.ParadasNuevas.ToDictionary(p => p.Id, p => p.Nombre);
        var rutaDe = datos.Salidas.ToDictionary(s => s.Id, s => datos.Rutas.Single(r => r.Id == s.RutaId).Clave);

        // Lunes 7, sábado 12 y domingo 13 de diciembre de 2026.
        var lunes = new DateOnly(2026, 12, 7);
        var sabado = new DateOnly(2026, 12, 12);
        var domingo = new DateOnly(2026, 12, 13);
        async Task<MemoryGeneracionRepository> Generar(DateOnly d)
        {
            var repo = new MemoryGeneracionRepository();
            await new GeneracionServiciosService(new MemoryCatalogoRepository(datos), repo).GenerarAsync(Dia(d));
            return repo;
        }
        var repoLunes = await Generar(lunes);
        var repoSabado = await Generar(sabado);
        var repoDomingo = await Generar(domingo);
        var tramos = repoLunes.Tramos.Concat(repoSabado.Tramos).Concat(repoDomingo.Tramos).GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First());

        List<Servicio> Desde(MemoryGeneracionRepository repo, string origen, string destino, TimeSpan hora, DateOnly d) =>
            repo.Servicios.Where(s => tramos[s.TramoId].OrigenId == paradaIds[origen] && tramos[s.TramoId].DestinoId == paradaIds[destino]
                && s.Salida == d.ToDateTime(TimeOnly.MinValue) + hora).ToList();
        int Asientos(MemoryGeneracionRepository repo, string salidaId) => repo.Asientos.Count(a => a.SalidaId == salidaId);
        int SalidasQueParten(MemoryGeneracionRepository repo, string origen, TimeSpan hora, DateOnly d) =>
            repo.Servicios.Where(s => tramos[s.TramoId].OrigenId == paradaIds[origen] && s.Salida == d.ToDateTime(TimeOnly.MinValue) + hora)
                .Select(s => s.SalidaId).Distinct().Count();

        var h0520 = new TimeSpan(5, 20, 0);
        var h0745 = new TimeSpan(7, 45, 0);

        // Un solo ómnibus que sale de Nueva Palmira a esa hora.
        check(SalidasQueParten(repoLunes, "Nueva Palmira", h0520, lunes) == 1, "Monday: exactly one Salida leaves Nueva Palmira at 05:20");
        check(SalidasQueParten(repoLunes, "Nueva Palmira", h0745, lunes) == 1, "Monday: exactly one Salida leaves Nueva Palmira at 07:45");
        check(SalidasQueParten(repoSabado, "Nueva Palmira", h0520, sabado) == 1, "Saturday: exactly one Salida leaves Nueva Palmira at 05:20");
        check(SalidasQueParten(repoSabado, "Nueva Palmira", h0745, sabado) == 1, "Saturday: exactly one Salida leaves Nueva Palmira at 07:45");
        check(SalidasQueParten(repoDomingo, "Nueva Palmira", h0745, domingo) == 1, "Sunday: exactly one Salida leaves Nueva Palmira at 07:45");

        // Una sola oferta de cada tramo compartido, con los 46 asientos del ómnibus de Colonia.
        foreach (var (repo, d, origen, destino, hora, nombre) in new[]
        {
            (repoLunes, lunes, "Nueva Palmira", "Carmelo", h0520, "Monday Nueva Palmira → Carmelo 05:20"),
            (repoSabado, sabado, "Nueva Palmira", "Carmelo", h0520, "Saturday Nueva Palmira → Carmelo 05:20"),
            (repoLunes, lunes, "Nueva Palmira", "Polancos", h0745, "Monday Nueva Palmira → Polancos 07:45"),
            (repoLunes, lunes, "Nueva Palmira", "Carmelo", h0745, "Monday Nueva Palmira → Carmelo 07:45"),
            (repoDomingo, domingo, "Nueva Palmira", "Polancos", h0745, "Sunday Nueva Palmira → Polancos 07:45"),
            (repoDomingo, domingo, "Nueva Palmira", "Carmelo", h0745, "Sunday Nueva Palmira → Carmelo 07:45"),
        })
        {
            var servicios = Desde(repo, origen, destino, hora, d);
            check(servicios.Count == 1 && servicios[0].Capacidad == 46 && Asientos(repo, servicios[0].SalidaId!) == 46, $"{nombre}: offered once, with 46 seats");
        }

        // La Salida compartida es la de la ruta que la porta (NP-COL / NP-COL-P).
        var carmelo0520 = Desde(repoLunes, "Nueva Palmira", "Carmelo", h0520, lunes).Single();
        check(rutaDe[carmelo0520.SalidaCatalogoId!] == "NP-COL", "the 05:20 Nueva Palmira → Carmelo service belongs to the NP-COL departure");
        var polancos0745 = Desde(repoLunes, "Nueva Palmira", "Polancos", h0745, lunes).Single();
        check(rutaDe[polancos0745.SalidaCatalogoId!] == "NP-COL-P", "the 07:45 Nueva Palmira → Polancos service belongs to the NP-COL-P departure");
        check(new[] { repoLunes, repoSabado, repoDomingo }.All(r => r.Salidas.All(s => rutaDe[s.SalidaCatalogoId!] != "NP-CAR-P")),
            "no Salida is generated for NP-CAR-P");

        // Todos los pares de las rutas absorbidas siguen disponibles (desde la Salida que las porta) y con tarifa.
        foreach (var (repo, d, absorbida, hora) in new[]
        {
            (repoLunes, lunes, "NP-CAR", h0520), (repoSabado, sabado, "NP-CAR", h0520),
            (repoLunes, lunes, "NP-CAR-P", h0745), (repoSabado, sabado, "NP-CAR-P", h0745), (repoDomingo, domingo, "NP-CAR-P", h0745)
        })
        {
            var ruta = datos.Rutas.Single(r => r.Clave == absorbida);
            var paradas = datos.ParadasRuta.Where(p => p.RutaId == ruta.Id).OrderBy(p => p.Orden).Select(p => nombres[p.ParadaId]).ToList();
            // La Salida que sale de Nueva Palmira a esa hora porta todos los pares (la hora de cada par intermedio es la de su propia parada).
            var salidaId = repo.Servicios.Where(s => tramos[s.TramoId].OrigenId == paradaIds["Nueva Palmira"] && s.Salida == d.ToDateTime(TimeOnly.MinValue) + hora)
                .Select(s => s.SalidaId).Distinct().Single();
            var faltantes = new List<string>();
            for (var i = 0; i < paradas.Count; i++)
            for (var j = i + 1; j < paradas.Count; j++)
            {
                var ofertas = repo.Servicios.Where(s => s.SalidaId == salidaId && tramos[s.TramoId].OrigenId == paradaIds[paradas[i]] && tramos[s.TramoId].DestinoId == paradaIds[paradas[j]]).ToList();
                var conTarifa = ofertas.Count == 1 && repo.Tarifas.Any(t => t.TramoId == ofertas[0].TramoId);
                if (ofertas.Count != 1 || !conTarifa) faltantes.Add($"{paradas[i]}→{paradas[j]}");
            }
            check(faltantes.Count == 0, $"{d:yyyy-MM-dd} {absorbida} {hora:hh\\:mm}: every stop pair stays searchable once with a tarifa{(faltantes.Count > 0 ? " (missing " + string.Join(", ", faltantes) + ")" : "")}");
        }

        // Los horarios publicados no cambian: el catálogo sigue mostrando las dos hojas.
        var publicados = (await new CatalogoService(new MemoryCatalogoRepository(datos)).SalidasDelDiaAsync(lunes)).Bloques.SelectMany(b => b.Salidas).ToList();
        check(publicados.Any(s => s.RutaClave == "NP-CAR" && s.Salida.Horas.First().Hora == new TimeOnly(5, 20))
            && publicados.Any(s => s.RutaClave == "NP-CAR-P" && s.Salida.Horas.First().Hora == new TimeOnly(7, 45)),
            "the published timetable still lists NP-CAR 05:20 and NP-CAR-P 07:45");

        // Diego (L36: «Es el mismo obmnibus q pasa y para en carmelo»): cada salida de NP-CAR con la misma hora y tipo de día que una de NP-COL
        // es ese ómnibus. NP-CAR 11:05 ahora la porta NP-COL 11:05 (un solo inventario de 46 asientos).
        check(SalidasQueParten(repoLunes, "Nueva Palmira", new TimeSpan(11, 5, 0), lunes) == 1, "Monday: exactly one Salida leaves Nueva Palmira at 11:05 (NP-CAR 11:05 is the NP-COL bus)");
        var carmelo1105 = Desde(repoLunes, "Nueva Palmira", "Carmelo", new TimeSpan(11, 5, 0), lunes);
        check(carmelo1105.Count == 1 && carmelo1105[0].Capacidad == 46 && rutaDe[carmelo1105[0].SalidaCatalogoId!] == "NP-COL", "Monday Nueva Palmira → Carmelo 11:05: offered once, from NP-COL, with 46 seats");
        // Las únicas salidas de NP-CAR sin salida de NP-COL a su hora (21:10 lunes a viernes y sábados) siguen siendo una Salida propia.
        var h2110 = new TimeSpan(21, 10, 0);
        foreach (var (repo, d, nombre) in new[] { (repoLunes, lunes, "Monday"), (repoSabado, sabado, "Saturday") })
        {
            var propias = Desde(repo, "Nueva Palmira", "Carmelo", h2110, d);
            check(SalidasQueParten(repo, "Nueva Palmira", h2110, d) == 1 && propias.Count == 1 && rutaDe[propias[0].SalidaCatalogoId!] == "NP-CAR" && propias[0].Capacidad == 28,
                $"{nombre}: NP-CAR 21:10 has no NP-COL departure and stays its own 28-seat Salida");
        }

        // FIN-037 (Diego: «≈09:55 (aproximada)»): Horarios muestra, de una salida absorbida, las horas PUBLICADAS de su portadora desde la parada
        // compartida (marcadas ≈ por ser aproximadas), las mismas que usa la búsqueda de itinerarios; no las que estimó el equipo (≈09:50).
        var vista = await new CatalogoService(new MemoryCatalogoRepository(datos)).ObtenerAsync();
        var salidasVista = vista.Bloques.SelectMany(b => b.Rutas).SelectMany(r => r.Salidas.Select(s => (Ruta: r.Clave, Salida: s))).ToDictionary(x => x.Salida.Id);
        var coincidenCompleto = new List<string>();
        foreach (var (absorbidaId, portadoraId) in SalidasCompartidas.Resolver(datos.Rutas, datos.Salidas, datos.Horas))
        {
            var abs = salidasVista[absorbidaId];
            var por = salidasVista[portadoraId].Salida;
            // La portadora puede pasar por la parada compartida y volver a una anterior: se toma la parada de la primera hora de la absorbida.
            var desde = por.Horas.FindIndex(h => h.Parada == abs.Salida.Horas[0].Parada && h.Hora == abs.Salida.Horas[0].Hora);
            var esperado = por.Horas.Skip(desde).Where(h => abs.Salida.Horas.Any(a => a.Parada == h.Parada)).Select(h => (h.Parada, h.Hora, h.Estimada)).ToList();
            var visto = abs.Salida.Horas.Select(h => (h.Parada, h.Hora, h.Estimada)).ToList();
            if (desde < 0 || !esperado.SequenceEqual(visto) || abs.Salida.Horas.Skip(1).Any(h => !h.Aproximada) || abs.Salida.Horas[0].Aproximada)
                coincidenCompleto.Add($"{abs.Ruta} {abs.Salida.Horas[0].Hora:HH\\:mm} {abs.Salida.Dias}");
        }
        check(coincidenCompleto.Count == 0, $"Horarios shows every absorbed departure with its carrier's hours from the shared stop onward, ≈ after the first{(coincidenCompleto.Count > 0 ? " (differs: " + string.Join("; ", coincidenCompleto) + ")" : "")}");

        // Los casos de Diego: Carmelo 09:20 → Nueva Palmira ≈09:55 (sábado) y 14:15 → ≈14:50 (domingo), iguales a la llegada de la búsqueda.
        foreach (var (d, repo, hora, llegada, nombre) in new[]
        {
            (sabado, repoSabado, new TimeSpan(9, 20, 0), new TimeSpan(9, 55, 0), "Saturday 09:20"),
            (domingo, repoDomingo, new TimeSpan(14, 15, 0), new TimeSpan(14, 50, 0), "Sunday 14:15")
        })
        {
            var delDia = (await new CatalogoService(new MemoryCatalogoRepository(datos)).SalidasDelDiaAsync(d)).Bloques.SelectMany(b => b.Salidas)
                .Single(s => s.RutaClave == "CAR-NP" && s.Salida.Horas[0].Hora == TimeOnly.FromTimeSpan(hora));
            var ultima = delDia.Salida.Horas[^1];
            var busqueda = Desde(repo, "Carmelo", "Nueva Palmira", hora, d).Single(x => rutaDe[x.SalidaCatalogoId!] == "COL-NP");
            check(ultima.Parada == "Nueva Palmira" && ultima.Hora == TimeOnly.FromTimeSpan(llegada) && ultima.Aproximada && !ultima.Estimada
                && busqueda.Llegada == d.ToDateTime(TimeOnly.MinValue) + llegada,
                $"Horarios {nombre} Carmelo → Nueva Palmira shows ≈{llegada:hh\\:mm}, the same arrival as the itinerary search");
        }

        // Las tarifas estimadas no cambian: el importe sale de las horas de las salidas propias, no de las absorbidas. Huella tomada antes de FIN-037.
        var tarifasPorPar = repoLunes.Tarifas.Select(t => (O: nombres[tramos[t.TramoId].OrigenId], D: nombres[tramos[t.TramoId].DestinoId], t.Importe, t.Estimada))
            .OrderBy(t => t.O, StringComparer.Ordinal).ThenBy(t => t.D, StringComparer.Ordinal).ToList();
        var huella = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
            string.Join("|", tarifasPorPar.Select(t => $"{t.O}>{t.D}={t.Importe}{(t.Estimada ? "e" : "")}"))))).Substring(0, 16);
        check(tarifasPorPar.Count == 34 && huella == "21B02DBB84AD1FF5", "estimated fares are unchanged by FIN-037 (fingerprint of every generated tarifa)");

        // La lista explícita se resuelve contra el catálogo y se valida contra la transcripción.
        var resueltas = SalidasCompartidas.Resolver(datos.Rutas, datos.Salidas, datos.Horas);
        check(resueltas.Count == 38 && resueltas.All(r => rutaDe[r.Key].EndsWith("-P") == rutaDe[r.Value].EndsWith("-P")
                && (rutaDe[r.Key].StartsWith("NP-CAR") ? rutaDe[r.Value].StartsWith("NP-COL") : rutaDe[r.Key].StartsWith("CAR-NP") && rutaDe[r.Value].StartsWith("COL-NP"))),
            "the shared list resolves to 38 catalog departures (16 NP-CAR + 3 NP-CAR-P + 17 CAR-NP + 2 CAR-NP-P), each carried by the Colonia route of its direction");
        var primeraHora = datos.Horas.Where(h => h.Orden == 1).ToDictionary(h => h.SalidaId, h => h.Hora);
        // Sentido inverso (Diego, L38: «Sí, es el ómnibus que viene de Colonia»): Carmelo → Nueva Palmira sale a la hora PUBLICADA en Carmelo
        // de una salida de Colonia → Nueva Palmira del mismo tipo de día. La salida absorbida no tiene Salida propia; sus pares los genera la
        // portadora con las horas publicadas de esta (la salida de Carmelo es la hora de Carmelo de la portadora, no su hora de origen).
        var paradaIdsPorNombre = sembrado.ParadasNuevas.ToDictionary(p => p.Nombre, p => p.Id);
        var ordenCarmelo = (string rutaClave) => datos.ParadasRuta.Single(p => p.RutaId == datos.Rutas.Single(r => r.Clave == rutaClave).Id && p.ParadaId == paradaIdsPorNombre["Carmelo"]).Orden;
        var publicadaEn = (string salidaId, int orden) => datos.Horas.Where(h => h.SalidaId == salidaId && h.Orden == orden && !h.Estimada).Select(h => (TimeSpan?)h.Hora).SingleOrDefault();
        var derivadas = new Dictionary<string, string>();
        foreach (var (absorbida, portadora) in new[] { ("CAR-NP", "COL-NP"), ("CAR-NP-P", "COL-NP-P") })
        {
            var rutaAbs = datos.Rutas.Single(r => r.Clave == absorbida).Id;
            var rutaPor = datos.Rutas.Single(r => r.Clave == portadora).Id;
            var orden = ordenCarmelo(portadora);
            foreach (var sal in datos.Salidas.Where(x => x.RutaId == rutaAbs))
            {
                var hora = primeraHora[sal.Id];
                var coincide = datos.Salidas.Where(c => c.RutaId == rutaPor && c.Dias == sal.Dias && publicadaEn(c.Id, orden) == hora).ToList();
                if (coincide.Count == 1) derivadas[sal.Id] = coincide[0].Id;
            }
        }
        check(derivadas.Count == 19 && derivadas.Keys.Count(k => rutaDe[k] == "CAR-NP") == 17 && derivadas.Keys.Count(k => rutaDe[k] == "CAR-NP-P") == 2
            && derivadas.All(d => resueltas.TryGetValue(d.Key, out var v) && v == d.Value)
            && resueltas.Keys.Where(k => rutaDe[k].StartsWith("CAR-NP")).All(derivadas.ContainsKey),
            "every CAR-NP / CAR-NP-P departure whose first hour equals a published Carmelo hour of a same-day-type Colonia departure (17 + 2) is shared with it, and only those");
        var carNp = datos.Salidas.Where(x => rutaDe[x.Id] == "CAR-NP").ToList();
        check(carNp.Count == 19 && carNp.Where(x => !derivadas.ContainsKey(x.Id)).Select(x => (x.Dias, primeraHora[x.Id])).OrderBy(x => x.Dias)
                .SequenceEqual([(DiasOperacion.LunesAViernes, new TimeSpan(6, 0, 0)), (DiasOperacion.Sabados, new TimeSpan(6, 55, 0))]),
            "CAR-NP 06:00 (LunesAViernes) and 06:55 (Sabados) have no Colonia bus and stay their own Salida");
        check(datos.Salidas.Where(x => rutaDe[x.Id] == "CAR-MER").All(x => !resueltas.ContainsKey(x.Id) && !resueltas.ContainsValue(x.Id)), "CAR-MER is untouched by the shared list");

        // Carmelo → Nueva Palmira 06:55 (lunes a viernes) es el ómnibus COL-NP de las 05:30: una oferta, 46 asientos, con la llegada publicada de la portadora.
        var h0655 = new TimeSpan(6, 55, 0);
        var inv = Desde(repoLunes, "Carmelo", "Nueva Palmira", h0655, lunes).Where(x => rutaDe[x.SalidaCatalogoId!] != "CAR-MER").ToList();
        check(inv.Count == 1 && rutaDe[inv[0].SalidaCatalogoId!] == "COL-NP" && inv[0].Capacidad == 46 && Asientos(repoLunes, inv[0].SalidaId!) == 46
            && inv[0].Llegada == lunes.ToDateTime(TimeOnly.MinValue) + new TimeSpan(7, 30, 0),
            "Monday Carmelo → Nueva Palmira 06:55: offered once, from the COL-NP 05:30 bus, 46 seats, arriving at its published 07:30");
        check(SalidasQueParten(repoLunes, "Colonia", new TimeSpan(5, 30, 0), lunes) == 1 && repoLunes.Servicios.Count(x => x.SalidaId == inv[0].SalidaId
                && tramos[x.TramoId].OrigenId == paradaIds["Carmelo"] && tramos[x.TramoId].DestinoId == paradaIds["Nueva Palmira"]) == 1,
            "the COL-NP 05:30 Salida carries the Carmelo → Nueva Palmira pair exactly once");
        // 13:00: CAR-NP 13:00 y COL-NP 11:25 (Carmelo 13:00); CAR-MER 13:00 sigue siendo su propia salida.
        var h1300 = new TimeSpan(13, 0, 0);
        var oferta1300 = Desde(repoLunes, "Carmelo", "Nueva Palmira", h1300, lunes).Select(x => rutaDe[x.SalidaCatalogoId!]).OrderBy(x => x).ToList();
        check(oferta1300.SequenceEqual(["CAR-MER", "COL-NP"]), "Monday Carmelo → Nueva Palmira 13:00: the COL-NP bus and the untouched CAR-MER Salida (no CAR-NP Salida)");
        // Si el ómnibus portador (COL-NP 05:30) no opera, la absorbida CAR-NP 06:55 se genera por su cuenta (28 asientos, sus propias horas).
        var portadora0530 = datos.Salidas.Single(x => rutaDe[x.Id] == "COL-NP" && x.Dias == DiasOperacion.LunesAViernes && primeraHora[x.Id] == new TimeSpan(5, 30, 0));
        portadora0530.Activo = false;
        var repoSinPortadora = await Generar(lunes);
        portadora0530.Activo = true;
        var tramosSinPortadora = repoSinPortadora.Tramos.ToDictionary(t => t.Id);
        var respaldo = repoSinPortadora.Servicios.Where(x => tramosSinPortadora[x.TramoId].OrigenId == paradaIds["Carmelo"] && tramosSinPortadora[x.TramoId].DestinoId == paradaIds["Nueva Palmira"]
            && x.Salida == lunes.ToDateTime(TimeOnly.MinValue) + h0655 && rutaDe[x.SalidaCatalogoId!] != "CAR-MER").ToList();
        check(respaldo.Count == 1 && rutaDe[respaldo[0].SalidaCatalogoId!] == "CAR-NP" && respaldo[0].Capacidad == 28,
            "when its COL-NP carrier does not operate, CAR-NP 06:55 is generated as its own 28-seat Salida");
        // CAR-NP 06:00 propia: 28 asientos.
        var propia0600 = Desde(repoLunes, "Carmelo", "Nueva Palmira", new TimeSpan(6, 0, 0), lunes).Where(x => rutaDe[x.SalidaCatalogoId!] == "CAR-NP").ToList();
        check(propia0600.Count == 1 && propia0600[0].Capacidad == 28, "Monday CAR-NP 06:00 stays its own 28-seat Salida");
        // CAR-NP-P 15:25 (lunes y sábado): el ómnibus COL-NP-P de las 14:00, con las horas de Polancos y Nueva Palmira de la portadora.
        var h1525 = new TimeSpan(15, 25, 0);
        foreach (var (repo, d, nombre) in new[] { (repoLunes, lunes, "Monday"), (repoSabado, sabado, "Saturday") })
        {
            check(SalidasQueParten(repo, "Carmelo", h1525, d) == 1, $"{nombre}: exactly one Salida leaves Carmelo at 15:25");
            foreach (var destino in new[] { "Polancos", "Nueva Palmira" })
            {
                var of = Desde(repo, "Carmelo", destino, h1525, d);
                check(of.Count == 1 && rutaDe[of[0].SalidaCatalogoId!] == "COL-NP-P" && of[0].Capacidad == 46, $"{nombre} Carmelo → {destino} 15:25: offered once, from COL-NP-P, 46 seats");
            }
        }

        // La lista no depende de una transcripción a mano: cada salida de NP-CAR está absorbida si y solo si NP-COL sale a la misma hora y tipo de día.
        var ncCol = datos.Rutas.Single(r => r.Clave == "NP-COL").Id;
        var ncCar = datos.Rutas.Single(r => r.Clave == "NP-CAR").Id;
        var npCar = datos.Salidas.Where(s => s.RutaId == ncCar).ToList();
        var coinciden = npCar.Where(s => datos.Salidas.Any(c => c.RutaId == ncCol && c.Dias == s.Dias && primeraHora[c.Id] == primeraHora[s.Id])).Select(s => s.Id).ToHashSet();
        check(npCar.Count == 18 && coinciden.Count == 16 && coinciden.SetEquals(resueltas.Keys.Where(k => rutaDe[k] == "NP-CAR")),
            "every NP-CAR departure with a same-hour, same-day-type NP-COL departure (16 of 18) is shared; the other 2 (21:10) are not");
        check(SalidasCompartidas.Validar(HorariosPublicados.Leer(json)).Count == 0, "the shared list matches the transcription (every absorbed stop sequence is a subsequence of its carrier)");
        var alterado = HorariosPublicados.Leer(json);
        alterado.Bloques!.SelectMany(b => b.Rutas!).Single(r => r.Clave == "NP-COL").Paradas!.Remove("Carmelo");
        check(SalidasCompartidas.Validar(alterado).Any(e => e.Contains("subsecuencia")), "a carrier missing an absorbed stop is reported");
        // Sentido inverso: la hora de la absorbida debe ser la hora publicada de la portadora en Carmelo, y Carmelo debe ser la primera parada absorbida.
        var horaCambiada = HorariosPublicados.Leer(json);
        horaCambiada.Bloques!.SelectMany(b => b.Rutas!).Single(r => r.Clave == "COL-NP").Salidas!.Single(x => x.Dias == "LunesAViernes" && x.Horas![0] == "05:30").Horas![2] = "06:56";
        check(SalidasCompartidas.Validar(horaCambiada).Any(e => e.Contains("CAR-NP 06:55 LunesAViernes") && e.Contains("no se encuentra")), "a carrier whose published Carmelo hour no longer equals the carried hour is reported");
        var sinCarmelo = HorariosPublicados.Leer(json);
        sinCarmelo.Bloques!.SelectMany(b => b.Rutas!).Single(r => r.Clave == "CAR-NP").Paradas![0] = "Polancos";
        check(SalidasCompartidas.Validar(sinCarmelo).Any(e => e.Contains("no es la parada 3")), "a carried departure that does not start at the carrier stop is reported");
    }
}
