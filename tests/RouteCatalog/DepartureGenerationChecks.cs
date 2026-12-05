using API_Berruti.Controllers.Catalogo;
using API_Berruti.Data.Catalogo;
using API_Berruti.DTOs.Catalogo;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Catalogo;
using API_Berruti.Services.Catalogo;
using Microsoft.AspNetCore.Mvc;

// FIN-017 T4 (S1-S4): una Salida por salida del catálogo y día, con paradas, asientos del vehículo y servicios sellados.
internal static class DepartureGenerationChecks
{
    private static readonly DateOnly Lunes = new(2026, 11, 9);

    private static GenerarServiciosDto Rango(DateOnly desde, DateOnly hasta) => new() { Desde = desde, Hasta = hasta };

    public static async Task RunAsync(string json, Action<bool, string> check)
    {
        var sembrado = Catalog.Build(json);
        var datos = Catalog.Data(sembrado);
        var rutaDe = datos.Salidas.ToDictionary(s => s.Id, s => datos.Rutas.Single(r => r.Id == s.RutaId));
        var nombres = sembrado.ParadasNuevas.ToDictionary(p => p.Id, p => p.Nombre);

        var repo = new MemoryGeneracionRepository();
        var service = new GeneracionServiciosService(new MemoryCatalogoRepository(datos), repo);
        // FIN-017 T11: las salidas del catálogo que son el mismo ómnibus que otra (SalidasCompartidas) no generan una Salida propia.
        var absorbidas = SalidasCompartidas.Resolver(datos.Rutas, datos.Salidas, datos.Horas);
        var esperadas = (await new CatalogoService(new MemoryCatalogoRepository(datos)).SalidasDelDiaAsync(Lunes)).Bloques
            .Sum(b => b.Salidas.Count(s => !absorbidas.ContainsKey(s.Salida.Id)));
        var resultado = await service.GenerarAsync(Rango(Lunes, Lunes));

        // Una Salida por salida del catálogo y día.
        check(esperadas > 0 && repo.Salidas.Count == esperadas && resultado.SalidasCreadas == esperadas && resultado.SalidasExistentes == 0,
            $"one Salida per catalog departure and operating day ({esperadas})");
        check(repo.Salidas.Select(s => (s.SalidaCatalogoId, s.Fecha)).Distinct().Count() == repo.Salidas.Count && repo.Salidas.All(s => s.Fecha == Lunes && s.SalidaCatalogoId != null),
            "each Salida links its catalog departure and date once");
        check(repo.Salidas.Select(s => s.Id).Distinct().Count() == repo.Salidas.Count && repo.Salidas.All(s => s.Id.StartsWith("SA-")), "Salida ids are unique SA- ids");

        // ParadaSalida: todas las paradas de la ruta en orden, también las sin hora.
        var paradasOk = repo.Salidas.All(s =>
        {
            var ruta = rutaDe[s.SalidaCatalogoId!];
            var esperado = datos.ParadasRuta.Where(p => p.RutaId == ruta.Id).OrderBy(p => p.Orden).Select(p => (p.Orden, p.ParadaId));
            return repo.Paradas.Where(p => p.SalidaId == s.Id).OrderBy(p => p.Orden).Select(p => (p.Orden, p.ParadaId)).SequenceEqual(esperado);
        });
        check(paradasOk, "ParadaSalida orders and stops match the route");
        var polancos = repo.Salidas.First(s => rutaDe[s.SalidaCatalogoId!].Clave == "NP-COL-P");
        var ordenPolancos = repo.Paradas.Single(p => p.SalidaId == polancos.Id && nombres[p.ParadaId] == "Polancos").Orden;
        check(ordenPolancos > 1, "a stop without a published time still gets its ParadaSalida");

        // Asientos y vehículo de la ruta.
        int Asientos(string ruta) => repo.Asientos.Count(a => a.SalidaId == repo.Salidas.First(s => rutaDe[s.SalidaCatalogoId!].Clave == ruta).Id);
        check(Asientos("NP-COL") == 46 && Asientos("CAR-MER") == 42, "AsientoSalida count equals the route's vehicle (46 NP-COL, 42 CAR-MER)");
        check(repo.Salidas.All(s => s.VehiculoId == rutaDe[s.SalidaCatalogoId!].VehiculoId && s.VehiculoId != null), "each Salida uses its route's vehicle");
        check(repo.Salidas.All(s =>
        {
            var numeros = repo.Asientos.Where(a => a.SalidaId == s.Id).Select(a => a.NumeroAsiento).Order().ToList();
            return numeros.SequenceEqual(Enumerable.Range(1, Vehiculo.Academicos.Single(v => v.Id == s.VehiculoId).CantidadAsientos));
        }), "each Salida has its own seats 1..N of its vehicle");

        // Servicios sellados con su salida.
        var porId = repo.Salidas.ToDictionary(s => s.Id);
        check(repo.Servicios.Count > 0 && repo.Servicios.All(s => s.SalidaId != null && porId.ContainsKey(s.SalidaId) && porId[s.SalidaId].SalidaCatalogoId == s.SalidaCatalogoId),
            "every pair-service carries the SalidaId of its own departure");
        check(repo.Servicios.GroupBy(s => s.SalidaCatalogoId).All(g => g.Select(s => s.SalidaId).Distinct().Count() == 1), "all pair-services of a departure share one Salida");
        check(repo.Servicios.All(s => s.OrdenEmbarque < s.OrdenDesembarque && s.OrdenEmbarque >= 1), "boarding order is before alighting order");
        var tramos = repo.Tramos.ToDictionary(t => t.Id);
        check(repo.Servicios.All(s =>
        {
            var paradas = repo.Paradas.Where(p => p.SalidaId == s.SalidaId).ToDictionary(p => p.Orden, p => p.ParadaId);
            return paradas[s.OrdenEmbarque!.Value] == tramos[s.TramoId].OrigenId && paradas[s.OrdenDesembarque!.Value] == tramos[s.TramoId].DestinoId;
        }), "the orders point at the tramo's origin and destination stops");
        check(repo.Servicios.All(s => s.PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica
            && s.Capacidad == Vehiculo.Academicos.Single(v => v.Id == porId[s.SalidaId!].VehiculoId).CantidadAsientos), "pair-services assign seats and take the vehicle's capacity");
        var deLaPolancos = repo.Servicios.Where(s => s.SalidaId == polancos.Id).ToList();
        check(deLaPolancos.Count == 10 && deLaPolancos.Any(s => s.OrdenEmbarque == ordenPolancos) && deLaPolancos.Any(s => s.OrdenDesembarque == ordenPolancos),
            "Polancos (estimated time) is a boundary of pair-services of its own Salida (5 stops → 10 pairs)");
        check(repo.Servicios.GroupBy(s => (s.SalidaCatalogoId, s.TramoId, s.Salida)).All(g => g.Count() == 1), "no duplicated pair-service");

        // Rango hasta el 31/12/2026 y rechazo más allá del calendario.
        var fin = new MemoryGeneracionRepository();
        var finSvc = new GeneracionServiciosService(new MemoryCatalogoRepository(datos), fin);
        var ultimoDia = await finSvc.GenerarAsync(Rango(new DateOnly(2026, 12, 31), new DateOnly(2026, 12, 31)));
        check(ultimoDia.SalidasCreadas > 0 && fin.Salidas.All(s => s.Fecha == new DateOnly(2026, 12, 31)), "31/12/2026 can be generated");
        var pasado = await new GeneracionServiciosController(finSvc).Generar(Rango(new DateOnly(2026, 12, 31), new DateOnly(2027, 1, 1)));
        check(pasado.Result is BadRequestObjectResult { Value: "La fecha hasta no puede superar el 31/12/2026, último año con calendario cargado." }, "a range ending after the loaded calendar is rejected (400)");
        var ancho = await new GeneracionServiciosController(finSvc).Generar(Rango(new DateOnly(2025, 12, 31), new DateOnly(2027, 1, 1)));
        check(ancho.Result is BadRequestObjectResult { Value: "El rango no puede superar 366 días." } && fin.Saves == 1, "a range wider than a year is rejected without saving");

        // Idempotencia: solapar rangos solo agrega las salidas que faltan.
        var solapado = new MemoryGeneracionRepository();
        var solSvc = new GeneracionServiciosService(new MemoryCatalogoRepository(datos), solapado);
        var d10 = new DateOnly(2026, 11, 10);
        var d11 = new DateOnly(2026, 11, 11);
        var primero = await solSvc.GenerarAsync(Rango(Lunes, d10));
        var solo11 = await new GeneracionServiciosService(new MemoryCatalogoRepository(datos), new MemoryGeneracionRepository()).GenerarAsync(Rango(d11, d11));
        var segundo = await solSvc.GenerarAsync(Rango(d10, d11));
        check(segundo.SalidasCreadas == solo11.SalidasCreadas && segundo.SalidasExistentes > 0 && segundo.TramosCreados == 0
            && solapado.Salidas.Count == primero.SalidasCreadas + solo11.SalidasCreadas, "overlapping ranges only add the missing departures");
        check(solapado.Salidas.Select(s => (s.SalidaCatalogoId, s.Fecha)).Distinct().Count() == solapado.Salidas.Count
            && solapado.Paradas.Select(p => (p.SalidaId, p.Orden)).Distinct().Count() == solapado.Paradas.Count
            && solapado.Asientos.Select(a => (a.SalidaId, a.NumeroAsiento)).Distinct().Count() == solapado.Asientos.Count
            && solapado.Servicios.Select(s => (s.SalidaCatalogoId, s.TramoId, s.Salida)).Distinct().Count() == solapado.Servicios.Count,
            "re-running never duplicates Salida, ParadaSalida, AsientoSalida or Servicio");
        var guardados = solapado.Saves;
        var repetido = await solSvc.GenerarAsync(Rango(Lunes, d11));
        check(repetido.ServiciosCreados == 0 && repetido.SalidasCreadas == 0 && solapado.Saves == guardados, "an exact repeat creates and saves nothing");

        // Un servicio faltante de una salida existente se agrega a esa misma salida.
        var faltante = new MemoryGeneracionRepository();
        var falSvc = new GeneracionServiciosService(new MemoryCatalogoRepository(datos), faltante);
        await falSvc.GenerarAsync(Rango(Lunes, Lunes));
        var quitado = faltante.Servicios.First();
        faltante.Servicios.Remove(quitado);
        var salidasAntes = faltante.Salidas.Count;
        var relleno = await falSvc.GenerarAsync(Rango(Lunes, Lunes));
        var repuesto = faltante.Servicios.Single(s => s.SalidaCatalogoId == quitado.SalidaCatalogoId && s.TramoId == quitado.TramoId && s.Salida == quitado.Salida);
        check(relleno.ServiciosCreados == 1 && relleno.SalidasCreadas == 0 && faltante.Salidas.Count == salidasAntes && repuesto.SalidaId == quitado.SalidaId
            && repuesto.OrdenEmbarque == quitado.OrdenEmbarque && repuesto.OrdenDesembarque == quitado.OrdenDesembarque,
            "a missing pair-service is re-created inside its existing Salida");

        // SA- contiguos desde el contador, con una sola actualización por lote.
        var contador = new MemoryGeneracionRepository { UltimoSalida = 1 };
        var cSvc = new GeneracionServiciosService(new MemoryCatalogoRepository(datos), contador);
        var lote = await cSvc.GenerarAsync(Rango(Lunes, new DateOnly(2026, 11, 15)));
        check(lote.SalidasCreadas > 20 && contador.ActualizacionesContador == 1 && contador.UltimoSalida == 1 + lote.SalidasCreadas
            && contador.Salidas.Select(s => int.Parse(s.Id[3..])).Order().SequenceEqual(Enumerable.Range(2, lote.SalidasCreadas)),
            "SA- ids are contiguous from the counter, reserved in one update for the whole batch");
        var agotado = new MemoryGeneracionRepository { UltimoSalida = 49999 };
        var agotadoResp = await new GeneracionServiciosController(new GeneracionServiciosService(new MemoryCatalogoRepository(datos), agotado)).Generar(Rango(Lunes, Lunes));
        check(agotadoResp.Result is ConflictObjectResult && agotado.Salidas.Count == 0 && agotado.UltimoSalida == 49999 && agotado.Servicios.Count == 0,
            "an exhausted SA- counter returns 409 and saves nothing");

        // Ruta sin vehículo: error explícito y no se guarda nada.
        var sinVehiculo = Catalog.Build(json);
        sinVehiculo.Rutas.Single(r => r.Clave == "NP-COL").VehiculoId = null;
        var sinRepo = new MemoryGeneracionRepository();
        var sinSvc = new GeneracionServiciosService(new MemoryCatalogoRepository(Catalog.Data(sinVehiculo)), sinRepo);
        var sinResp = await new GeneracionServiciosController(sinSvc).Generar(Rango(Lunes, Lunes));
        check(sinResp.Result is ConflictObjectResult { Value: string texto } && texto.Contains("NP-COL") && texto.Contains("no tiene vehículo")
            && sinRepo.Saves == 0 && sinRepo.Salidas.Count == 0 && sinRepo.Servicios.Count == 0 && sinRepo.Tramos.Count == 0 && sinRepo.UltimoSalida == 0,
            "a route without a vehicle is rejected explicitly and nothing is saved");
    }
}
