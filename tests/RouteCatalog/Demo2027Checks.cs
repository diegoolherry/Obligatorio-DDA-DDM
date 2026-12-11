using API_Berruti.Data.Catalogo;
using API_Berruti.DTOs.Catalogo;
using API_Berruti.Models.Catalogo;
using API_Berruti.Repositories.Catalogo;
using API_Berruti.Services.Catalogo;

static class Demo2027Checks
{
    public static async Task RunAsync(string json, Action<bool, string> check)
    {
        var archivo = HorariosPublicados.Leer(json);
        var catalogo = HorariosPublicados.Construir(archivo, []);
        var plan = PlanDemostracion2027.Crear(archivo, catalogo.Bloques, catalogo.Feriados, catalogo.Excepciones);
        var finFuente = catalogo.Bloques.Single(b => b.Clave == "NP-COL").VigenteHasta;
        var calendario2026 = SnapshotCalendario(Catalog.Data(catalogo));

        check(plan.Desde == new DateOnly(2027, 1, 1) && plan.Hasta == new DateOnly(2027, 12, 31), "demo 2027 spans the full year");
        check(plan.BloquesAExtender.Count == 1 && plan.BloquesAExtender[0].Clave == "NP-COL", "only the recognized expiring source block is extended");
        check(plan.FeriadosAAgregar.Count == 5 && plan.FeriadosAAgregar.Any(f => f.Fecha == new DateTime(2027, 7, 18)), "five fixed holidays are planned for 2027");
        check(plan.ExcepcionesAAgregar.Count == 4 && plan.ExcepcionesAAgregar.Any(e => e.Desde == new DateTime(2027, 3, 22) && e.Hasta == new DateTime(2027, 3, 28) && e.Tipo == TipoExcepcion.ConsultarAgencia), "Tourism exception moves to March 22–28, 2027");

        var extendido = catalogo.Bloques.Select(b => plan.BloquesAExtender.Any(p => p.Id == b.Id)
            ? new BloqueHorario { Id = b.Id, Clave = b.Clave, Nombre = b.Nombre, Empresa = b.Empresa, FuenteUrl = b.FuenteUrl, Activo = b.Activo, VigenteDesde = b.VigenteDesde, VigenteHasta = new DateTime(2027, 12, 31) }
            : b).ToList();
        var replay = PlanDemostracion2027.Crear(archivo, extendido, catalogo.Feriados.Concat(plan.FeriadosAAgregar), catalogo.Excepciones.Concat(plan.ExcepcionesAAgregar));
        check(replay.BloquesAExtender.Count == 0 && replay.FeriadosAAgregar.Count == 0 && replay.ExcepcionesAAgregar.Count == 0, "applying the planned calendar is idempotent");

        var feriadoConflictivo = catalogo.Feriados.Concat([new Feriado { Fecha = new DateTime(2027, 1, 1), Nombre = "Conflicto" }]);
        check(Rechaza(() => PlanDemostracion2027.Crear(archivo, catalogo.Bloques, feriadoConflictivo, catalogo.Excepciones)) && catalogo.Bloques.Single(b => b.Clave == "NP-COL").VigenteHasta == finFuente, "a conflicting holiday fails closed without changing the source block");
        var excepcionConflictiva = catalogo.Excepciones.Concat([new ExcepcionCalendario { Id = "conflict", Desde = new DateTime(2027, 3, 23), Hasta = new DateTime(2027, 3, 24), Tipo = TipoExcepcion.SinServicio, Motivo = "Conflicto" }]);
        check(Rechaza(() => PlanDemostracion2027.Crear(archivo, catalogo.Bloques, catalogo.Feriados, excepcionConflictiva)) && catalogo.Bloques.Single(b => b.Clave == "NP-COL").VigenteHasta == finFuente, "overlapping incompatible exceptions fail closed without changing the source block");
        check(Rechaza(() => PlanDemostracion2027.Crear(archivo, catalogo.Bloques.Where(b => b.Clave != "NP-COL"), catalogo.Feriados, catalogo.Excepciones)), "a missing recognized source block fails closed");
        var fuenteFutura = HorariosPublicados.Leer(json);
        fuenteFutura.Feriados![0].Fecha = "2027-01-01";
        check(Rechaza(() => PlanDemostracion2027.Crear(fuenteFutura, catalogo.Bloques, catalogo.Feriados, catalogo.Excepciones)) && catalogo.Bloques.Single(b => b.Clave == "NP-COL").VigenteHasta == finFuente, "preflight rejects an unexpected source year without mutating the stored block");

        ComprobarArgumentos(check);

        var repositorioQ1 = new MemoryGeneracionRepository();
        var generadorQ1 = new GeneracionServiciosService(new MemoryCatalogoRepository(CatalogoExtendido(archivo, json)), repositorioQ1);
        var rangosQ1 = new List<(DateOnly Desde, DateOnly Hasta)>();
        var finQ1 = new DateOnly(2027, 3, 31);
        Task<ResultadoGeneracionDto> GenerarLoteQ1(GenerarServiciosDto dto)
        {
            rangosQ1.Add((dto.Desde!.Value, dto.Hasta!.Value));
            return generadorQ1.GenerarAsync(dto);
        }
        var planQ1 = PlanDemostracion2027.Crear(archivo, catalogo.Bloques, catalogo.Feriados, catalogo.Excepciones);
        var primerTrimestre = await PlanDemostracion2027.GenerarPorLotesAsync(planQ1, GenerarLoteQ1, null, finQ1);
        check(rangosQ1.Count > 1 && rangosQ1.All(r => r.Hasta.DayNumber - r.Desde.DayNumber + 1 <= PlanReinicioLocal.DiasPorLote),
            "first-quarter generation runs in bounded batches of at most three days");
        check(rangosQ1[0].Desde == new DateOnly(2027, 1, 1) && rangosQ1[^1].Hasta == finQ1 && rangosQ1.Zip(rangosQ1.Skip(1)).All(p => p.Second.Desde == p.First.Hasta.AddDays(1)),
            "first-quarter batches are contiguous from January 1 and end exactly on March 31");
        check(primerTrimestre.Lotes == rangosQ1.Count && repositorioQ1.Salidas.Any(s => s.Fecha.Year == 2027 && s.Fecha.Month == 1) && repositorioQ1.Salidas.Any(s => s.Fecha.Year == 2027 && s.Fecha.Month == 3),
            "first-quarter generation creates January and March output");
        check(repositorioQ1.Salidas.All(s => s.Fecha <= finQ1) && repositorioQ1.Servicios.All(s => DateOnly.FromDateTime(s.Salida) <= finQ1),
            "first-quarter generation creates nothing after March 31");
        var serviciosQ1 = repositorioQ1.Servicios.Count;
        var salidasQ1 = repositorioQ1.Salidas.Count;
        var restoDelAnio = await PlanDemostracion2027.GenerarPorLotesAsync(planQ1, GenerarLoteQ1);
        check(restoDelAnio.ServiciosCreados > 0 && repositorioQ1.Servicios.Count == serviciosQ1 + restoDelAnio.ServiciosCreados
            && repositorioQ1.Salidas.Count == salidasQ1 + restoDelAnio.SalidasCreadas
            && repositorioQ1.Servicios.Select(s => s.Id).Distinct().Count() == repositorioQ1.Servicios.Count
            && repositorioQ1.Salidas.Select(s => s.Id).Distinct().Count() == repositorioQ1.Salidas.Count
            && repositorioQ1.Servicios.Count(s => s.Salida < new DateTime(2027, 4, 1)) == serviciosQ1,
            "rerunning the full year after the first quarter only creates April to December without duplicating the first quarter");
        check(restoDelAnio.ServiciosExistentes == serviciosQ1, "the full-year rerun reports the first-quarter services as existing");

        var repositorio = new MemoryGeneracionRepository();
        var generador = new GeneracionServiciosService(new MemoryCatalogoRepository(Catalog.Data(catalogo)), repositorio);
        await generador.GenerarAsync(new GenerarServiciosDto { Desde = new DateOnly(2026, 1, 1), Hasta = new DateOnly(2026, 12, 31) });
        var snapshot2026 = Snapshot(repositorio, 2026);
        foreach (var bloque in plan.BloquesAExtender) bloque.VigenteHasta = plan.Hasta.ToDateTime(TimeOnly.MinValue);
        catalogo.Feriados.AddRange(plan.FeriadosAAgregar);
        catalogo.Excepciones.AddRange(plan.ExcepcionesAAgregar);
        var datos = Catalog.Data(catalogo);
        check(calendario2026 == SnapshotCalendario(datos), "extending 2027 preserves every 2026 calendar resolution");
        generador = new GeneracionServiciosService(new MemoryCatalogoRepository(datos), repositorio);
        var rangos = new List<(DateOnly Desde, DateOnly Hasta)>();
        Task<ResultadoGeneracionDto> GenerarLote(GenerarServiciosDto dto)
        {
            rangos.Add((dto.Desde!.Value, dto.Hasta!.Value));
            return generador.GenerarAsync(dto);
        }
        var primera = await PlanDemostracion2027.GenerarPorLotesAsync(plan, GenerarLote);
        check(rangos.Count > 1 && rangos.All(r => r.Hasta.DayNumber - r.Desde.DayNumber + 1 <= PlanReinicioLocal.DiasPorLote),
            "2027 generation runs in bounded batches, never as one full-year transaction");
        check(rangos[0].Desde == plan.Desde && rangos[^1].Hasta == plan.Hasta && rangos.Zip(rangos.Skip(1)).All(p => p.Second.Desde == p.First.Hasta.AddDays(1)),
            "2027 batches are contiguous and cover January 1 to December 31 without gaps or overlaps");
        check(primera.Lotes == rangos.Count && primera.ServiciosCreados > 0, "batch totals report every batch and the created services");
        check(primera.ServiciosCreados > 0 && repositorio.Salidas.Any(s => s.Fecha.Year == 2027 && s.Fecha.Month == 1) && repositorio.Salidas.Any(s => s.Fecha == new DateOnly(2027, 12, 31)), "the existing generator creates January and December 2027 output");
        check(snapshot2026 == Snapshot(repositorio, 2026), "generating 2027 preserves existing 2026 operational IDs and fields");
        check(CalendarioYSalidasCorrectos(datos, repositorio), "all 365 days resolve expected calendar rules and eligible generated departures");
        var salidasAntes = repositorio.Salidas.Count;
        var serviciosAntes = repositorio.Servicios.Count;
        var segunda = await PlanDemostracion2027.GenerarPorLotesAsync(plan, GenerarLote);
        check(segunda.SalidasCreadas == 0 && segunda.ServiciosCreados == 0 && repositorio.Salidas.Count == salidasAntes && repositorio.Servicios.Count == serviciosAntes, "repeating full-year generation does not duplicate output");
    }

    private static API_Berruti.Repositories.Catalogo.DatosCatalogo CatalogoExtendido(ArchivoHorarios archivo, string json)
    {
        var catalogo = HorariosPublicados.Construir(archivo, []);
        var plan = PlanDemostracion2027.Crear(archivo, catalogo.Bloques, catalogo.Feriados, catalogo.Excepciones);
        foreach (var bloque in plan.BloquesAExtender) bloque.VigenteHasta = plan.Hasta.ToDateTime(TimeOnly.MinValue);
        catalogo.Feriados.AddRange(plan.FeriadosAAgregar);
        catalogo.Excepciones.AddRange(plan.ExcepcionesAAgregar);
        return Catalog.Data(catalogo);
    }

    private static void ComprobarArgumentos(Action<bool, string> check)
    {
        const string Base = "--sembrar-demo-2027", Confirmado = "--sembrar-demo-2027-confirmado";
        bool Valido(string[] args, bool produccion, DateOnly desde, DateOnly hasta) =>
            PlanDemostracion2027.TryLeerArgumentos(args, produccion, out var rango) && rango == (desde, hasta);
        bool Invalido(string[] args, bool produccion) => !PlanDemostracion2027.TryLeerArgumentos(args, produccion, out _);
        var inicio = new DateOnly(2027, 1, 1);
        check(Valido([Base], false, inicio, new DateOnly(2027, 12, 31)), "demo args: base argument alone generates the full year");
        check(Valido([Confirmado], true, inicio, new DateOnly(2027, 12, 31)), "demo args: confirmed argument alone generates the full year in Production");
        check(Valido([Base, "--hasta=2027-03"], false, inicio, new DateOnly(2027, 3, 31)), "demo args: base with --hasta=2027-03 ends March 31");
        check(Valido([Confirmado, "--hasta=2027-03"], true, inicio, new DateOnly(2027, 3, 31)), "demo args: confirmed with --hasta=2027-03 ends March 31 in Production");
        check(Valido([Base, "--hasta=2027-02"], false, inicio, new DateOnly(2027, 2, 28)), "demo args: --hasta=2027-02 ends February 28");
        check(Valido([Base, "--hasta=2027-12"], false, inicio, new DateOnly(2027, 12, 31)), "demo args: --hasta=2027-12 ends December 31");
        foreach (var malo in new[] { "--hasta=2028-01", "--hasta=2026-12", "--hasta=2027-13", "--hasta=2027-00", "--hasta=2027-3", "--hasta=", "--hasta= ", "--hasta=2027-03-01", "--HASTA=2027-03" })
            check(Invalido([Base, malo], false), $"demo args: {malo} is rejected");
        check(Invalido([Base, "--hasta=2027-03", "--hasta=2027-03"], false), "demo args: duplicated --hasta is rejected");
        check(Invalido([Base, "--otro"], false), "demo args: an unknown extra argument is rejected");
        check(Invalido(["--hasta=2027-03", Base], false), "demo args: --hasta before the seed argument is rejected");
        check(Invalido(["--hasta=2027-03"], false), "demo args: --hasta alone is rejected");
        check(Invalido([Confirmado], false) && Invalido([Confirmado, "--hasta=2027-03"], false), "demo args: confirmed argument outside Production is rejected");
        check(Invalido([Base], true) && Invalido([Base, "--hasta=2027-03"], true), "demo args: base argument in Production is rejected");
        check(Invalido([Base, "--hasta=2027-03", "--otro"], false), "demo args: three arguments are rejected");
        check(Invalido([], false), "demo args: no arguments are rejected");
    }

    private static bool Rechaza(Action action)
    {
        try { action(); return false; }
        catch (InvalidOperationException) { return true; }
    }

    private static string Snapshot(MemoryGeneracionRepository repo, int year)
    {
        var salidaIds = repo.Salidas.Where(x => x.Fecha.Year == year).Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        return string.Join("|", new[]
        {
            string.Join(";", repo.Salidas.Where(x => x.Fecha.Year == year).OrderBy(x => x.Id).Select(x => $"{x.Id}:{x.Fecha:O}:{x.VehiculoId}:{x.SalidaCatalogoId}")),
            string.Join(";", repo.Servicios.Where(x => x.Salida.Year == year).OrderBy(x => x.Id).Select(x => $"{x.Id}:{x.TramoId}:{x.Salida:O}:{x.Llegada:O}:{x.Capacidad}:{x.PoliticaAsiento}:{x.SalidaCatalogoId}:{x.SalidaId}:{x.OrdenEmbarque}:{x.OrdenDesembarque}")),
            string.Join(";", repo.Tramos.OrderBy(x => x.Id).Select(x => $"{x.Id}:{x.OrigenId}:{x.DestinoId}")),
            string.Join(";", repo.Tarifas.Where(x => x.VigenteDesde.Year <= year && x.VigenteHasta.Year >= year).OrderBy(x => x.Id).Select(x => $"{x.Id}:{x.TramoId}:{x.Importe}:{x.VigenteDesde:O}:{x.VigenteHasta:O}:{x.Estimada}")),
            string.Join(";", repo.Paradas.Where(x => salidaIds.Contains(x.SalidaId)).OrderBy(x => x.SalidaId).ThenBy(x => x.Orden).Select(x => $"{x.SalidaId}:{x.Orden}:{x.ParadaId}")),
            string.Join(";", repo.Asientos.Where(x => salidaIds.Contains(x.SalidaId)).OrderBy(x => x.SalidaId).ThenBy(x => x.NumeroAsiento).Select(x => $"{x.SalidaId}:{x.NumeroAsiento}"))
        });
    }

    private static string SnapshotCalendario(API_Berruti.Repositories.Catalogo.DatosCatalogo datos) => string.Join(";", Enumerable.Range(0, 365)
        .SelectMany(day => datos.Bloques.Select(b =>
        {
            var fecha = new DateOnly(2026, 1, 1).AddDays(day);
            var r = CalendarioCatalogo.Resolver(fecha, b, datos.Feriados, datos.Excepciones);
            return $"{fecha:O}:{b.Clave}:{r.Estado}:{r.Motivo}:{string.Join(',', r.Dias.Order())}";
        })));

    private static bool CalendarioYSalidasCorrectos(API_Berruti.Repositories.Catalogo.DatosCatalogo datos, MemoryGeneracionRepository repo)
    {
        var portadoras = SalidasCompartidas.Resolver(datos.Rutas, datos.Salidas, datos.Horas);
        var rutas = datos.Rutas.ToDictionary(x => x.Id);
        var bloques = datos.Bloques.ToDictionary(x => x.Id);
        var salidasCatalogo = datos.Salidas.ToDictionary(x => x.Id);
        for (var fecha = new DateOnly(2027, 1, 1); fecha <= new DateOnly(2027, 12, 31); fecha = fecha.AddDays(1))
        {
            var cierre = fecha is { Month: 1, Day: 1 } or { Month: 5, Day: 1 } or { Month: 12, Day: 25 };
            var turismo = fecha >= new DateOnly(2027, 3, 22) && fecha <= new DateOnly(2027, 3, 28);
            var feriado = datos.Feriados.Any(f => DateOnly.FromDateTime(f.Fecha) == fecha);
            var esperado = cierre ? EstadoDia.SinServicio : turismo ? EstadoDia.ConsultarAgencia : EstadoDia.Opera;
            var elegibles = new HashSet<string>(StringComparer.Ordinal);
            foreach (var salida in datos.Salidas)
            {
                var ruta = rutas[salida.RutaId];
                var resolucion = CalendarioCatalogo.Resolver(fecha, bloques[ruta.BloqueId], datos.Feriados, datos.Excepciones);
                if (resolucion.Estado != esperado || (esperado == EstadoDia.Opera
                    ? !resolucion.Dias.SetEquals(TiposEsperados(fecha, feriado))
                    : resolucion.Dias.Count != 0)) return false;
                if (esperado != EstadoDia.Opera || !resolucion.Dias.Contains(salida.Dias)) continue;
                if (portadoras.TryGetValue(salida.Id, out var portadoraId))
                {
                    var portadora = salidasCatalogo[portadoraId];
                    var rutaPortadora = rutas[portadora.RutaId];
                    var operaPortadora = CalendarioCatalogo.Resolver(fecha, bloques[rutaPortadora.BloqueId], datos.Feriados, datos.Excepciones);
                    if (operaPortadora.Estado == EstadoDia.Opera && operaPortadora.Dias.Contains(portadora.Dias)) continue;
                }
                elegibles.Add(salida.Id);
            }
            var generadas = repo.Salidas.Where(x => x.Fecha == fecha).Select(x => x.SalidaCatalogoId!).ToHashSet(StringComparer.Ordinal);
            if (!generadas.SetEquals(elegibles)) return false;
        }
        return true;
    }

    private static IReadOnlySet<DiasOperacion> TiposEsperados(DateOnly fecha, bool feriado)
    {
        if (feriado || fecha.DayOfWeek == DayOfWeek.Sunday) return new HashSet<DiasOperacion> { DiasOperacion.DomingosYFeriados };
        if (fecha.DayOfWeek == DayOfWeek.Saturday) return new HashSet<DiasOperacion> { DiasOperacion.Sabados, DiasOperacion.LunesASabado };
        var tipos = new HashSet<DiasOperacion> { DiasOperacion.LunesAViernes, DiasOperacion.LunesASabado };
        if (fecha.DayOfWeek is DayOfWeek.Monday or DayOfWeek.Friday) tipos.Add(DiasOperacion.LunesYViernes);
        return tipos;
    }
}
