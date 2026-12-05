using API_Berruti.Data;
using API_Berruti.Data.Catalogo;
using API_Berruti.DTOs.Catalogo;
using API_Berruti.Models.Catalogo;
using API_Berruti.Models.Location;
using API_Berruti.Models.Operational;
using API_Berruti.Services.Catalogo;
using API_Berruti.Services.Vehiculos;

// FIN-017 T6 (S8 reinicio local genera todo el catálogo, S9 cobrador en todos los servicios). Sin base de datos: el plan del
// reinicio y el escenario demo son funciones puras, y la generación por lotes se ejecuta sobre el repositorio en memoria.
internal static class ResetChecks
{
    private static readonly DateOnly Hoy = new(2026, 11, 23);
    private static readonly DateOnly Ultimo = new(2026, 12, 31);

    public static async Task RunAsync(string json, Action<bool, string> check)
    {
        PlanChecks(check);
        var (escenario, dias) = DemoRangeChecks(check);
        await GenerationChecksAsync(json, check, escenario, dias);
        AssignmentChecks(check);
    }

    private static void PlanChecks(Action<bool, string> check)
    {
        var montevideo = TimeZoneInfo.FindSystemTimeZoneById("America/Montevideo");
        // 02:30 UTC del 24/11 es todavía el 23/11 a las 23:30 en Uruguay (UTC-3).
        check(PlanReinicioLocal.Hoy(new DateTimeOffset(2026, 11, 24, 2, 30, 0, TimeSpan.Zero), montevideo) == Hoy
            && PlanReinicioLocal.Hoy(new DateTimeOffset(2026, 11, 24, 3, 0, 0, TimeSpan.Zero), montevideo) == Hoy.AddDays(1),
            "reset day is the local Uruguay date, not the UTC date");

        var plan = PlanReinicioLocal.Crear(Hoy, Ultimo);
        check(plan.Desde == Hoy && plan.Hasta == Ultimo && plan.Dias == 39 && !plan.SinTrabajo, "the reset plan covers the reset day through 31/12 (39 days from 23/11/2026)");
        check(plan.Lotes[0].Desde == Hoy && plan.Lotes[^1].Hasta == Ultimo
            && plan.Lotes.Zip(plan.Lotes.Skip(1)).All(par => par.Second.Desde == par.First.Hasta.AddDays(1)),
            "the chunks are contiguous, without gaps or overlaps, from the reset day to 31/12");
        check(plan.Lotes.All(l => l.Hasta.DayNumber - l.Desde.DayNumber + 1 <= PlanReinicioLocal.DiasPorLote) && plan.Lotes.Count == 13 && PlanReinicioLocal.DiasPorLote == 3,
            "every chunk spans at most three days (39 days → 13 chunks)");
        check(PlanReinicioLocal.Crear(Ultimo, Ultimo) is { SinTrabajo: false, Dias: 1 } uno && uno.Lotes.Count == 1, "the last day alone is one chunk of one day");
        var sinTrabajo = PlanReinicioLocal.Crear(Ultimo.AddDays(1), Ultimo);
        check(sinTrabajo.SinTrabajo && sinTrabajo.Dias == 0 && sinTrabajo.Lotes.Count == 0, "a reset after the last loaded day is an explicit no-op with no chunks");
        check(PlanReinicioLocal.Crear(Hoy, Ultimo, 1).Lotes.Count == 39 && PlanReinicioLocal.Crear(Hoy, Ultimo, 1000).Lotes.Count == 1, "the chunk size is a parameter");
        check(PlanReinicioLocal.UltimoDia([new Feriado { Fecha = new DateTime(2026, 5, 1) }, new Feriado { Fecha = new DateTime(2026, 12, 25) }]) == Ultimo
            && PlanReinicioLocal.UltimoDia([new Feriado { Fecha = new DateTime(2027, 1, 1) }, new Feriado { Fecha = new DateTime(2026, 12, 25) }]) == new DateOnly(2027, 12, 31),
            "the last loaded day is 31/12 of the last year with a holiday calendar");
        var lotes = PlanReinicioLocal.Particionar(Enumerable.Range(1, 2500).ToList(), 1000);
        check(lotes.Select(l => l.Count).SequenceEqual([1000, 1000, 500]) && lotes.SelectMany(l => l).SequenceEqual(Enumerable.Range(1, 2500)) && PlanReinicioLocal.Particionar(new List<int>(), 1000).Count == 0,
            "bulk inserts are partitioned in order without losing or repeating rows");
    }

    private static (EscenarioOperativo Escenario, int Dias) DemoRangeChecks(Action<bool, string> check)
    {
        var desde = Hoy.ToDateTime(TimeOnly.MinValue);
        var hasta = Ultimo.ToDateTime(TimeOnly.MinValue);
        var e = EscenarioOperativoDemo.ConstruirRango(desde, hasta);
        const int dias = 39;
        check(e.Paradas.Select(p => p.Nombre).SequenceEqual(["Ombúes", "Radial de Conchillas", "Colonia"]) && e.Tramos.Count == 2,
            "the demo range keeps the three named stops and two tramos (shared by every day)");
        check(e.Servicios.Count == dias * 2 && e.Salidas.Count == dias, "the demo range has one transfer flow (2 services, 1 departure) per day");
        check(e.Salidas.Select(s => s.Fecha).SequenceEqual(Enumerable.Range(0, dias).Select(i => Hoy.AddDays(i))), "demo departures are one per day, from the reset day through 31/12, in order");
        check(e.Salidas.Select(s => s.Id).SequenceEqual(Enumerable.Range(1, dias).Select(n => $"SA-{n}")), "demo departures are numbered SA-1 .. SA-39 so the counter can be set to 39");
        check(e.Salidas.All(s => s.VehiculoId == Vehiculo.IdPara(46) && s.SalidaCatalogoId is null), "every demo departure uses the 46-seat vehicle and is not a catalog departure");
        var vehiculo = Vehiculo.Academicos.Single(v => v.Id == Vehiculo.IdPara(46));
        var asientosEsperados = InventarioSalida.CrearAsientos(e.Salidas[0], vehiculo).Select(a => a.NumeroAsiento).Order().ToList();
        check(e.AsientosSalida.Count == dias * 46 && e.Salidas.All(s => e.AsientosSalida.Where(a => a.SalidaId == s.Id).Select(a => a.NumeroAsiento).Order().SequenceEqual(asientosEsperados)),
            "each demo departure has the 46 seats of the vehicle layout, taken from InventarioSalida");
        check(e.ParadasSalida.Count == dias * 2 && e.Salidas.All(s => e.ParadasSalida.Where(p => p.SalidaId == s.Id).OrderBy(p => p.Orden).Select(p => (p.Orden, p.ParadaId))
            .SequenceEqual([(1, e.Paradas[1].Id), (2, e.Paradas[2].Id)])), "each demo departure has Radial de Conchillas and Colonia as ordered stops");

        var porDia = e.Servicios.GroupBy(s => s.Salida.Date).OrderBy(g => g.Key).ToList();
        var vueltaOk = porDia.Count == dias;
        foreach (var (grupo, i) in porDia.Select((g, i) => (g, i)))
        {
            var dia = desde.AddDays(i);
            var primero = grupo.Single(s => s.TramoId == e.Tramos[0].Id);
            var segundo = grupo.Single(s => s.TramoId == e.Tramos[1].Id);
            vueltaOk &= grupo.Key == dia && primero.Salida == dia.AddHours(8) && primero.Llegada == dia.AddHours(8).AddMinutes(30) && primero.Capacidad == 30
                && primero.PoliticaAsiento == PoliticaAsiento.SinAsiento && primero.SalidaId is null && primero.OrdenEmbarque is null
                && segundo.Salida == dia.AddHours(8).AddMinutes(45) && segundo.Llegada == dia.AddHours(10) && segundo.Capacidad == 46
                && segundo.PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica && segundo.SalidaId == e.Salidas[i].Id && segundo.OrdenEmbarque == 1 && segundo.OrdenDesembarque == 2
                && (segundo.Salida - primero.Llegada).TotalMinutes == 15;
        }
        check(vueltaOk, "every day has Ombúes→Radial (no seat, 08:00–08:30) and Radial→Colonia (46 seats, 08:45–10:00) with a 15-minute transfer");
        check(e.Tarifas.Count == 2 && e.Tarifas.Select(t => t.Importe).SequenceEqual([100.00m, 250.00m]) && e.Tarifas.All(t => !t.Estimada && t.VigenteDesde == desde && t.VigenteHasta == hasta),
            "the two demo tarifas (100 and 250 UYU, not estimated) cover the reset day through 31/12");
        check(e.Servicios.Select(s => s.Id).Distinct().Count() == e.Servicios.Count, "demo service ids are unique across days");

        var vacio = EscenarioOperativoDemo.ConstruirRango(hasta.AddDays(1), hasta);
        check(vacio.Servicios.Count == 0 && vacio.Salidas.Count == 0 && vacio.Tarifas.Count == 0 && vacio.AsientosSalida.Count == 0, "an empty demo range creates no services, departures, seats or tarifas");
        var unico = EscenarioOperativoDemo.Construir(new DateTime(2031, 5, 12, 17, 45, 0));
        check(unico.Salidas.Single().Id == "SA-1" && unico.Servicios.Count == 2 && unico.Tarifas.All(t => t.VigenteHasta == t.VigenteDesde.AddYears(1)), "the single-day scenario keeps its contract");
        return (e, dias);
    }

    private static async Task GenerationChecksAsync(string json, Action<bool, string> check, EscenarioOperativo demo, int diasDemo)
    {
        // Mismo orden que el reinicio: demo primero (sus paradas, tramos y tarifas), catálogo reutilizando las paradas por nombre y luego los lotes.
        var sembrado = HorariosPublicados.Construir(HorariosPublicados.Leer(json), demo.Paradas);
        var datos = Catalog.Data(sembrado);
        var ultimo = PlanReinicioLocal.UltimoDia(datos.Feriados);
        var plan = PlanReinicioLocal.Crear(Hoy, ultimo);
        check(ultimo == Ultimo, "the last loaded calendar day of the shipped catalog is 31/12/2026");

        var repo = new MemoryGeneracionRepository { UltimoSalida = demo.Salidas.Count };
        repo.Tramos.AddRange(demo.Tramos);
        repo.Tarifas.AddRange(demo.Tarifas);
        var servicio = new GeneracionServiciosService(new MemoryCatalogoRepository(datos), repo);
        var resultados = new List<ResultadoGeneracionDto>();
        var maximoAsientos = 0;
        foreach (var lote in plan.Lotes)
        {
            var antes = repo.Asientos.Count;
            resultados.Add(await servicio.GenerarAsync(new GenerarServiciosDto { Desde = lote.Desde, Hasta = lote.Hasta }));
            maximoAsientos = Math.Max(maximoAsientos, repo.Asientos.Count - antes);
        }

        check(resultados.Sum(r => r.SalidasCreadas) == repo.Salidas.Count && repo.Salidas.Count > 0 && repo.Saves == plan.Lotes.Count,
            "one transaction (save) per chunk, and every catalog departure of the range is created");
        check(repo.Salidas.Select(s => s.Fecha).Min() == Hoy && repo.Salidas.Select(s => s.Fecha).Max() <= Ultimo && repo.Salidas.All(s => s.Fecha >= Hoy), "generated departures cover the reset day onwards and never go past 31/12");
        check(resultados.All(r => r.RutasSinHorasCompletas.Count == 0), "no chunk reports a route with incomplete hours");

        // Cada ruta del catálogo opera algún día del rango y genera pares.
        var claveDe = datos.Salidas.ToDictionary(s => s.Id, s => datos.Rutas.Single(r => r.Id == s.RutaId).Clave);
        var conServicios = repo.Servicios.Select(s => claveDe[s.SalidaCatalogoId!]).ToHashSet();
        // FIN-017 T11: NP-CAR-P es el mismo ómnibus que NP-COL-P y vende sus pares desde esa ruta.
        var compartidas = SalidasCompartidas.Resolver(datos.Rutas, datos.Salidas, datos.Horas);
        foreach (var ruta in datos.Rutas)
            if (!conServicios.Contains(ruta.Clave) && datos.Salidas.Where(s => s.RutaId == ruta.Id).All(s => compartidas.ContainsKey(s.Id) && conServicios.Contains(claveDe[compartidas[s.Id]])))
                conServicios.Add(ruta.Clave);
        var cubiertas = datos.Rutas.Select(r => r.Clave).Where(conServicios.Contains).ToList();
        check(cubiertas.Count == datos.Rutas.Count, $"every catalog route has services in the range ({cubiertas.Count}/{datos.Rutas.Count})");
        var ultimoDia = repo.Salidas.Max(s => s.Fecha);
        check(ultimoDia.Month == 12 && ultimoDia.Day >= 24, "departures are generated up to the end of December (the last operating day)");

        // Ids SA- sin choque con la demo; el contador queda en demo + generadas.
        var idsCatalogo = repo.Salidas.Select(s => s.Id).ToList();
        check(idsCatalogo.Distinct().Count() == idsCatalogo.Count && idsCatalogo.Intersect(demo.Salidas.Select(s => s.Id)).Count() == 0
            && idsCatalogo.First() == $"SA-{diasDemo + 1}" && repo.UltimoSalida == diasDemo + repo.Salidas.Count && repo.ActualizacionesContador == plan.Lotes.Count,
            "catalog departures continue the SA- counter after the demo ones, with no collision and one counter update per chunk");

        // Tramos y tarifas: la demo conserva sus dos tarifas; todo tramo con servicios tiene tarifa válida en cada día que se vende.
        check(repo.Tramos.Count(t => demo.Tramos.Any(d => d.Id == t.Id)) == 2 && repo.Tramos.Select(t => (t.OrigenId, t.DestinoId)).Distinct().Count() == repo.Tramos.Count,
            "catalog generation reuses the two demo tramos and never duplicates a stop pair");
        check(demo.Tarifas.All(d => repo.Tarifas.Contains(d) && !d.Estimada), "the demo tarifas are kept untouched (not estimated)");
        var sinTarifa = repo.Servicios.Where(s => !repo.Tarifas.Any(t => t.TramoId == s.TramoId && t.VigenteDesde.Date <= s.Salida.Date && t.VigenteHasta.Date >= s.Salida.Date)).ToList();
        check(sinTarifa.Count == 0, "every generated service has a tarifa covering its day (estimated or demo)");
        var nuevas = repo.Tarifas.Except(demo.Tarifas).ToList();
        check(nuevas.Count > 0 && nuevas.All(t => t.Estimada) && nuevas.All(t => t.VigenteHasta == Ultimo.ToDateTime(TimeOnly.MinValue))
            && resultados.Sum(r => r.TarifasCreadas) == nuevas.Count && resultados[0].TarifasConservadas >= 2,
            "the catalog adds only estimated tarifas ending 31/12 and conserves the demo ones");
        check(repo.Tarifas.GroupBy(t => t.TramoId).All(g => g.Count() <= 2), "chunking does not accumulate redundant tarifas per tramo");

        // Acotado: ninguna transacción guarda cerca de toda la ventana.
        var totalAsientos = repo.Asientos.Count;
        check(maximoAsientos > 0 && maximoAsientos * 10 < totalAsientos, $"no chunk stores more than a tenth of the seat rows (max {maximoAsientos} of {totalAsientos})");

        // Idempotencia: repetir todos los lotes no crea nada.
        var salidasAntes = repo.Salidas.Count;
        var serviciosAntes = repo.Servicios.Count;
        var tarifasAntes = repo.Tarifas.Count;
        var repetidos = new List<ResultadoGeneracionDto>();
        foreach (var lote in plan.Lotes) repetidos.Add(await servicio.GenerarAsync(new GenerarServiciosDto { Desde = lote.Desde, Hasta = lote.Hasta }));
        check(repetidos.All(r => r.SalidasCreadas == 0 && r.ServiciosCreados == 0 && r.TarifasCreadas == 0)
            && repo.Salidas.Count == salidasAntes && repo.Servicios.Count == serviciosAntes && repo.Tarifas.Count == tarifasAntes,
            "repeating every chunk creates no departure, service or tarifa");

        // Una sola ventana grande daría el mismo resultado, pero en una sola transacción.
        var unica = new MemoryGeneracionRepository { UltimoSalida = demo.Salidas.Count };
        unica.Tramos.AddRange(demo.Tramos);
        unica.Tarifas.AddRange(demo.Tarifas);
        await new GeneracionServiciosService(new MemoryCatalogoRepository(datos), unica).GenerarAsync(new GenerarServiciosDto { Desde = Hoy, Hasta = Ultimo });
        check(unica.Saves == 1 && unica.Servicios.Count == repo.Servicios.Count && unica.Asientos.Count == repo.Asientos.Count && unica.Salidas.Count == repo.Salidas.Count,
            "chunked generation yields exactly the services, seats and departures of one single-window generation");

        // El cobrador ve todos los servicios: demo + catálogo.
        var todos = demo.Servicios.Select(s => s.Id).Concat(repo.Servicios.Select(s => s.Id)).ToList();
        var asignaciones = PlanReinicioLocal.Asignaciones(["US-9"], todos);
        check(asignaciones.Count == todos.Count && todos.All(id => asignaciones.Count(a => a.ServicioId == id && a.UsuarioId == "US-9") == 1),
            "the demo collector is assigned to every demo and catalog service exactly once");
    }

    private static void AssignmentChecks(Action<bool, string> check)
    {
        var servicios = Enumerable.Range(1, 5).Select(n => $"S{n}").ToList();
        var a = PlanReinicioLocal.Asignaciones(["US-1", "US-2"], servicios);
        check(a.Count == 10 && a.Select(x => (x.UsuarioId, x.ServicioId)).Distinct().Count() == 10, "every collector is assigned to every service, with no duplicates");
        check(PlanReinicioLocal.Asignaciones([], servicios).Count == 0 && PlanReinicioLocal.Asignaciones(["US-1"], []).Count == 0, "no collectors or no services means no assignments");
    }
}
