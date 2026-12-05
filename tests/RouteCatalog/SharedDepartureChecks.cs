using API_Berruti.Data.Catalogo;
using API_Berruti.DTOs.Catalogo;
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

        // La lista explícita se resuelve contra el catálogo y se valida contra la transcripción.
        var resueltas = SalidasCompartidas.Resolver(datos.Rutas, datos.Salidas, datos.Horas);
        check(resueltas.Count == 19 && resueltas.All(r => rutaDe[r.Key].EndsWith("-P") == rutaDe[r.Value].EndsWith("-P") && rutaDe[r.Value].StartsWith("NP-COL")),
            "the shared list resolves to 19 catalog departures (16 NP-CAR + 3 NP-CAR-P), each carried by its NP-COL route");
        // La lista no depende de una transcripción a mano: cada salida de NP-CAR está absorbida si y solo si NP-COL sale a la misma hora y tipo de día.
        var primeraHora = datos.Horas.Where(h => h.Orden == 1).ToDictionary(h => h.SalidaId, h => h.Hora);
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
    }
}
