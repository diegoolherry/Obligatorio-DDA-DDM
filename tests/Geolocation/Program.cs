using System.Reflection;
using System.Security.Claims;
using API_Berruti.Controllers.Location;
using API_Berruti.DTOs.Location;
using API_Berruti.Models.Location;
using API_Berruti.Repositories.Location;
using API_Berruti.Services.Location;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

// Pruebas unitarias de MVP-009: servicio de ubicación con repositorio en memoria y controlador sin HTTP ni MySQL.
var fallos = 0;
var pruebas = 0;
async Task Prueba(string nombre, Func<Task<bool>> comprobar)
{
    pruebas++;
    try
    {
        if (!await comprobar()) throw new InvalidOperationException("comprobación falsa");
        Console.WriteLine($"PASS: {nombre}");
    }
    catch (Exception e) { fallos++; Console.Error.WriteLine($"FAIL: {nombre} ({e.GetType().Name}: {e.Message})"); }
}

var configuracionDemo = new Dictionary<string, string?>
{
    ["Ubicacion:PeriodicidadSegundos"] = "30",
    ["Ubicacion:MargenPeriodicidadSegundos"] = "10",
    ["Ubicacion:UmbralDesactualizacionSegundos"] = "120",
    ["Ubicacion:VelocidadPromedioKmH"] = "60",
    ["Ubicacion:ToleranciaDemoraMinutos"] = "5",
    ["Ubicacion:ZonaHoraria"] = "America/Montevideo",
    ["Ubicacion:Destinos:Colonia:Latitud"] = "-34.4626",
    ["Ubicacion:Destinos:Colonia:Longitud"] = "-57.8400",
};
ParametrosUbicacion Parametros(Dictionary<string, string?>? cambios = null)
{
    var valores = new Dictionary<string, string?>(configuracionDemo);
    foreach (var (k, v) in cambios ?? new()) valores[k] = v;
    return ParametrosUbicacion.Desde(new ConfigurationBuilder().AddInMemoryCollection(valores).Build());
}

// Servicio demo: Radial -> Colonia, llegada programada 10:00 hora de Uruguay (UTC-3) = 13:00 UTC.
var ahoraInicial = new DateTimeOffset(2026, 11, 11, 12, 0, 0, TimeSpan.Zero);
const string Cobrador = "publico-cobrador";
const string OtroCobrador = "publico-otro";
const string ServicioId = "SV-COLONIA";
const string ServicioSinDestino = "SV-SIN-DESTINO";

(RepositorioMemoria, RelojFijo, UbicacionService) Crear(ParametrosUbicacion? p = null)
{
    var repo = new RepositorioMemoria();
    repo.Usuarios[Cobrador] = "US-2";
    repo.Usuarios[OtroCobrador] = "US-9";
    repo.Servicios.Add(new ServicioUbicacionDto { Id = ServicioId, Origen = "Radial de Conchillas", Destino = "Colonia",
        Salida = new DateTime(2026, 11, 11, 8, 45, 0), Llegada = new DateTime(2026, 11, 11, 10, 0, 0) });
    repo.Servicios.Add(new ServicioUbicacionDto { Id = ServicioSinDestino, Origen = "Ombúes", Destino = "Radial de Conchillas",
        Salida = new DateTime(2026, 11, 11, 8, 0, 0), Llegada = new DateTime(2026, 11, 11, 8, 30, 0) });
    repo.Asignaciones.Add(("US-2", ServicioId));
    repo.Asignaciones.Add(("US-2", ServicioSinDestino));
    var reloj = new RelojFijo(ahoraInicial);
    return (repo, reloj, new UbicacionService(repo, p ?? Parametros(), reloj));
}
static PublicarPosicionRequest Pos(decimal? lat, decimal? lon) => new() { Latitud = lat, Longitud = lon };

async Task<bool> Lanza<T>(Func<Task> accion) where T : Exception
{
    try { await accion(); return false; } catch (T) { return true; }
}

// S1/S2: publicación aceptada.
await Prueba("S2 publicación aceptada conserva cobrador, servicio, posición y recepción UTC", async () =>
{
    var (repo, _, service) = Crear();
    var r = await service.PublicarAsync(Cobrador, ServicioId, Pos(-34.30m, -57.95m));
    var p = repo.Posiciones.Single();
    return p.UsuarioId == "US-2" && p.ServicioId == ServicioId && p.Latitud == -34.30m && p.Longitud == -57.95m
        && p.RecibidaUtc == ahoraInicial.UtcDateTime && p.RecibidaUtc.Kind == DateTimeKind.Utc
        && r.Id == p.Id && r.ServicioId == ServicioId && r.RecibidaUtc == p.RecibidaUtc
        && r.IntervaloSegundos == null && r.CumplePeriodicidad == null && r.PeriodicidadSegundos == 30 && repo.Guardados == 1;
});
await Prueba("S2 la periodicidad se contrasta con el parámetro (dentro y fuera de periodicidad + margen)", async () =>
{
    var (_, reloj, service) = Crear();
    await service.PublicarAsync(Cobrador, ServicioId, Pos(-34.30m, -57.95m));
    reloj.Avanzar(TimeSpan.FromSeconds(40));
    var dentro = await service.PublicarAsync(Cobrador, ServicioId, Pos(-34.31m, -57.94m));
    reloj.Avanzar(TimeSpan.FromSeconds(41));
    var fuera = await service.PublicarAsync(Cobrador, ServicioId, Pos(-34.32m, -57.93m));
    return dentro.IntervaloSegundos == 40 && dentro.CumplePeriodicidad == true
        && fuera.IntervaloSegundos == 41 && fuera.CumplePeriodicidad == false;
});

// S1: rechazos sin escrituras ni reemplazo de la última posición.
async Task<bool> RechazaSinEscribir<T>(string publico, string servicio, PublicarPosicionRequest solicitud) where T : Exception
{
    var (repo, reloj, service) = Crear();
    await service.PublicarAsync(Cobrador, ServicioId, Pos(-34.30m, -57.95m));
    var ultima = repo.Posiciones.Single();
    var guardados = repo.Guardados;
    reloj.Avanzar(TimeSpan.FromSeconds(30));
    var lanzo = await Lanza<T>(() => service.PublicarAsync(publico, servicio, solicitud));
    var consulta = await service.ConsultarAsync(ServicioId);
    return lanzo && repo.Posiciones.Count == 1 && repo.Guardados == guardados
        && consulta.UltimaPosicion?.RecibidaUtc == ultima.RecibidaUtc && consulta.UltimaPosicion.Latitud == -34.30m;
}
await Prueba("S1 cobrador no asignado al servicio: 403 lógico sin escrituras", () =>
    RechazaSinEscribir<UnauthorizedAccessException>(OtroCobrador, ServicioId, Pos(-34.4m, -57.9m)));
await Prueba("S1 identidad sin usuario: 403 lógico sin escrituras", () =>
    RechazaSinEscribir<UnauthorizedAccessException>("publico-inexistente", ServicioId, Pos(-34.4m, -57.9m)));
await Prueba("S1 servicio inexistente: 404 lógico sin escrituras", () =>
    RechazaSinEscribir<KeyNotFoundException>(Cobrador, "SV-NO-EXISTE", Pos(-34.4m, -57.9m)));
await Prueba("S1 latitud ausente: 400 lógico sin escrituras", () =>
    RechazaSinEscribir<ArgumentException>(Cobrador, ServicioId, Pos(null, -57.9m)));
await Prueba("S1 longitud ausente: 400 lógico sin escrituras", () =>
    RechazaSinEscribir<ArgumentException>(Cobrador, ServicioId, Pos(-34.4m, null)));
await Prueba("S1 latitud fuera de rango (90.000001): 400 lógico sin escrituras", () =>
    RechazaSinEscribir<ArgumentException>(Cobrador, ServicioId, Pos(90.000001m, -57.9m)));
await Prueba("S1 longitud fuera de rango (-180.000001): 400 lógico sin escrituras", () =>
    RechazaSinEscribir<ArgumentException>(Cobrador, ServicioId, Pos(-34.4m, -180.000001m)));
await Prueba("S1 límites de rango (90, 180) se aceptan", async () =>
{
    var (repo, _, service) = Crear();
    await service.PublicarAsync(Cobrador, ServicioId, Pos(90m, 180m));
    await service.PublicarAsync(Cobrador, ServicioId, Pos(-90m, -180m));
    return repo.Posiciones.Count == 2;
});
await Prueba("S1 más de 6 decimales: 400 lógico (la columna guarda 6)", () =>
    RechazaSinEscribir<ArgumentException>(Cobrador, ServicioId, Pos(-34.1234567m, -57.9m)));
await Prueba("S6 el cobrador lista solo sus servicios asignados; sin usuario es 403 lógico", async () =>
{
    var (_, _, service) = Crear();
    var propios = await service.ListarServiciosAsignadosAsync(Cobrador, 1, 10);
    var ajenos = await service.ListarServiciosAsignadosAsync(OtroCobrador, 1, 10);
    return propios.Items.Select(s => s.Id).OrderBy(x => x).SequenceEqual(new[] { ServicioId, ServicioSinDestino }.OrderBy(x => x))
        && ajenos.Items.Count == 0 && ajenos.Total == 0
        && await Lanza<UnauthorizedAccessException>(() => service.ListarServiciosAsignadosAsync("publico-inexistente", 1, 10));
});

// FIN-017 S9/S10: listados solo del día local de Uruguay, ordenados por salida y paginados.
ServicioUbicacionDto Servicio(string id, DateTime salida) =>
    new() { Id = id, Origen = "Origen", Destino = "Destino", Salida = salida, Llegada = salida.AddHours(1) };
void SembrarBordesDelDia(RepositorioMemoria repo)
{
    repo.Servicios.Add(Servicio("SV-AYER", new DateTime(2026, 11, 10, 23, 59, 0)));
    repo.Servicios.Add(Servicio("SV-HOY-ULTIMO", new DateTime(2026, 11, 11, 23, 59, 0)));
    repo.Servicios.Add(Servicio("SV-HOY-PRIMERO", new DateTime(2026, 11, 11, 0, 0, 0)));
    repo.Servicios.Add(Servicio("SV-MANANA", new DateTime(2026, 11, 12, 0, 0, 0)));
}
await Prueba("S10 el pasajero lista solo los servicios del día local de Uruguay (bordes 00:00 y 23:59)", async () =>
{
    // 2026-11-12 02:30 UTC = 2026-11-11 23:30 en Uruguay: "hoy" es el 11, no el 12 de UTC.
    var (repo, _, _) = Crear();
    SembrarBordesDelDia(repo);
    var service = new UbicacionService(repo, Parametros(), new RelojFijo(new DateTimeOffset(2026, 11, 12, 2, 30, 0, TimeSpan.Zero)));
    var pagina = await service.ListarServiciosAsync(1, 50);
    var ids = pagina.Items.Select(s => s.Id).OrderBy(x => x).ToArray();
    return ids.SequenceEqual(new[] { "SV-HOY-PRIMERO", "SV-HOY-ULTIMO", ServicioId, ServicioSinDestino }.OrderBy(x => x)) && pagina.Total == 4;
});
await Prueba("S10 el listado del pasajero se ordena por hora de salida", async () =>
{
    var (repo, _, service) = Crear();
    SembrarBordesDelDia(repo);
    var pagina = await service.ListarServiciosAsync(1, 50);
    return pagina.Items.Select(s => s.Id).SequenceEqual(new[] { "SV-HOY-PRIMERO", ServicioSinDestino, ServicioId, "SV-HOY-ULTIMO" });
});
await Prueba("S10 paginación: página llena, última página parcial y página posterior vacía con el mismo total", async () =>
{
    var (repo, _, service) = Crear();
    SembrarBordesDelDia(repo);
    var p1 = await service.ListarServiciosAsync(1, 3);
    var p2 = await service.ListarServiciosAsync(2, 3);
    var p3 = await service.ListarServiciosAsync(3, 3);
    return p1.Items.Select(s => s.Id).SequenceEqual(new[] { "SV-HOY-PRIMERO", ServicioSinDestino, ServicioId })
        && p2.Items.Select(s => s.Id).SequenceEqual(new[] { "SV-HOY-ULTIMO" }) && p3.Items.Count == 0
        && p1.Total == 4 && p2.Total == 4 && p3.Total == 4
        && p1.Pagina == 1 && p2.Pagina == 2 && p3.Pagina == 3 && p1.Tamano == 3;
});
await Prueba("S9 el cobrador lista sus servicios asignados de hoy, ordenados y paginados", async () =>
{
    var (repo, _, service) = Crear();
    SembrarBordesDelDia(repo);
    repo.Asignaciones.Add(("US-2", "SV-MANANA"));
    repo.Asignaciones.Add(("US-2", "SV-HOY-ULTIMO"));
    // SV-HOY-PRIMERO es de hoy pero no está asignado a US-2.
    var p1 = await service.ListarServiciosAsignadosAsync(Cobrador, 1, 2);
    var p2 = await service.ListarServiciosAsignadosAsync(Cobrador, 2, 2);
    return p1.Items.Select(s => s.Id).SequenceEqual(new[] { ServicioSinDestino, ServicioId })
        && p2.Items.Select(s => s.Id).SequenceEqual(new[] { "SV-HOY-ULTIMO" }) && p1.Total == 3 && p2.Total == 3;
});
await Prueba("S9/S10 página o tamaño inválidos son 400 lógico; el tamaño 50 se acepta", async () =>
{
    var (_, _, service) = Crear();
    var invalidos = new[] { (0, 10), (-1, 10), (1, 0), (1, 51) };
    foreach (var (pagina, tamano) in invalidos)
    {
        if (!await Lanza<ArgumentException>(() => service.ListarServiciosAsync(pagina, tamano))) return false;
        if (!await Lanza<ArgumentException>(() => service.ListarServiciosAsignadosAsync(Cobrador, pagina, tamano))) return false;
    }
    return (await service.ListarServiciosAsync(1, 50)).Tamano == 50;
});

await Prueba("S10 una página enorme (int.MaxValue) no desborda el salto: items vacío con el mismo total, para pasajero y cobrador", async () =>
{
    var (repo, _, service) = Crear();
    SembrarBordesDelDia(repo);
    repo.Asignaciones.Add(("US-2", "SV-HOY-ULTIMO"));
    var totalCobrador = (await service.ListarServiciosAsignadosAsync(Cobrador, 1, 50)).Total;
    if (totalCobrador != 3) return false;
    foreach (var tamano in new[] { 10, 50 })
    {
        var pasajero = await service.ListarServiciosAsync(int.MaxValue, tamano);
        var cobrador = await service.ListarServiciosAsignadosAsync(Cobrador, int.MaxValue, tamano);
        if (pasajero.Items.Count != 0 || pasajero.Total != 4 || pasajero.Pagina != int.MaxValue || pasajero.Tamano != tamano) return false;
        if (cobrador.Items.Count != 0 || cobrador.Total != totalCobrador || cobrador.Pagina != int.MaxValue) return false;
    }
    return true;
});
await Prueba("S9 el cobrador se resuelve antes de validar la paginación: identidad inválida con página inválida es 403, no 400; el pasajero sigue validando primero", async () =>
{
    var (_, _, service) = Crear();
    if (!await Lanza<UnauthorizedAccessException>(() => service.ListarServiciosAsignadosAsync("publico-inexistente", 0, 10))) return false;
    if (!await Lanza<UnauthorizedAccessException>(() => service.ListarServiciosAsignadosAsync("publico-inexistente", 1, 51))) return false;
    if (!await Lanza<ArgumentException>(() => service.ListarServiciosAsignadosAsync(Cobrador, 0, 10))) return false;
    var http = (await Controlador(service, "publico-inexistente").ListarAsignados(0, 10)).Result!;
    return Estado(http) == 403 && await Lanza<ArgumentException>(() => service.ListarServiciosAsync(0, 10));
});

// S3/S4: consulta del pasajero.
await Prueba("S3 sin posiciones: sinDatos, sin llegada y con motivo", async () =>
{
    var (_, _, service) = Crear();
    var c = await service.ConsultarAsync(ServicioId);
    return c.UltimaPosicion == null && !c.Desactualizada && c.LlegadaAproximada == null
        && c.EstadoDemora == EstadoDemora.SinDatos && !string.IsNullOrWhiteSpace(c.Motivo) && c.DatosFicticios
        && c.Servicio.Id == ServicioId && c.Servicio.Destino == "Colonia";
});
await Prueba("S3 consulta de servicio inexistente: 404 lógico", async () =>
{
    var (_, _, service) = Crear();
    return await Lanza<KeyNotFoundException>(() => service.ConsultarAsync("SV-NO-EXISTE"));
});
await Prueba("S4 posición vigente lejos del destino a tiempo: llegada aproximada y enHorario", async () =>
{
    // ~30 km al norte de Colonia a 60 km/h -> ~30 min: 12:00 UTC + 30 = 09:30 local, antes de 10:00.
    var (_, reloj, service) = Crear();
    await service.PublicarAsync(Cobrador, ServicioId, Pos(-34.1928m, -57.8400m));
    reloj.Avanzar(TimeSpan.FromSeconds(60));
    var c = await service.ConsultarAsync(ServicioId);
    var esperado = new DateTime(2026, 11, 11, 9, 30, 0);
    return c.UltimaPosicion is { AntiguedadSegundos: 60 } && !c.Desactualizada && c.EstadoDemora == EstadoDemora.EnHorario
        && c.LlegadaAproximada is { } l && Math.Abs((l - esperado).TotalMinutes) < 1 && c.Motivo == null;
});
await Prueba("S4 llegada aproximada después de la llegada programada + tolerancia: conDemora", async () =>
{
    // Misma distancia (~30 min) publicada a 12:40 UTC -> 10:10 local > 10:00 + 5.
    var (_, reloj, service) = Crear();
    reloj.Avanzar(TimeSpan.FromMinutes(40));
    await service.PublicarAsync(Cobrador, ServicioId, Pos(-34.1928m, -57.8400m));
    var c = await service.ConsultarAsync(ServicioId);
    return c.EstadoDemora == EstadoDemora.ConDemora && c.LlegadaAproximada is { } l
        && Math.Abs((l - new DateTime(2026, 11, 11, 10, 10, 0)).TotalMinutes) < 1;
});
await Prueba("S4 llegada dentro de la tolerancia sigue enHorario", async () =>
{
    // Publicada 12:34 UTC -> llega ~10:04 local, dentro de 10:00 + 5.
    var (_, reloj, service) = Crear();
    reloj.Avanzar(TimeSpan.FromMinutes(34));
    await service.PublicarAsync(Cobrador, ServicioId, Pos(-34.1928m, -57.8400m));
    var c = await service.ConsultarAsync(ServicioId);
    return c.EstadoDemora == EstadoDemora.EnHorario;
});
await Prueba("S3/S4 posición con antigüedad mayor al umbral: desactualizada, sinDatos y sin llegada", async () =>
{
    var (_, reloj, service) = Crear();
    await service.PublicarAsync(Cobrador, ServicioId, Pos(-34.1928m, -57.8400m));
    reloj.Avanzar(TimeSpan.FromSeconds(121));
    var c = await service.ConsultarAsync(ServicioId);
    return c.UltimaPosicion is { AntiguedadSegundos: 121 } && c.Desactualizada && c.EstadoDemora == EstadoDemora.SinDatos
        && c.LlegadaAproximada == null && !string.IsNullOrWhiteSpace(c.Motivo);
});
await Prueba("S3 antigüedad igual al umbral sigue vigente", async () =>
{
    var (_, reloj, service) = Crear();
    await service.PublicarAsync(Cobrador, ServicioId, Pos(-34.1928m, -57.8400m));
    reloj.Avanzar(TimeSpan.FromSeconds(120));
    var c = await service.ConsultarAsync(ServicioId);
    return !c.Desactualizada && c.EstadoDemora != EstadoDemora.SinDatos;
});
await Prueba("S4 destino sin referencia configurada: sinDatos sin inventar llegada", async () =>
{
    var (_, _, service) = Crear();
    await service.PublicarAsync(Cobrador, ServicioSinDestino, Pos(-34.0m, -57.9m));
    var c = await service.ConsultarAsync(ServicioSinDestino);
    return c.UltimaPosicion != null && !c.Desactualizada && c.EstadoDemora == EstadoDemora.SinDatos
        && c.LlegadaAproximada == null && !string.IsNullOrWhiteSpace(c.Motivo);
});
await Prueba("S3 la consulta toma la recepción más reciente del servicio", async () =>
{
    var (_, reloj, service) = Crear();
    await service.PublicarAsync(Cobrador, ServicioId, Pos(-34.30m, -57.95m));
    reloj.Avanzar(TimeSpan.FromSeconds(30));
    await service.PublicarAsync(Cobrador, ServicioId, Pos(-34.40m, -57.85m));
    var c = await service.ConsultarAsync(ServicioId);
    return c.UltimaPosicion is { Latitud: -34.40m, Longitud: -57.85m };
});

// S5: parámetros configurables y visibles.
await Prueba("S5 la respuesta expone los parámetros académicos configurados", async () =>
{
    var (_, _, service) = Crear(Parametros(new() { ["Ubicacion:UmbralDesactualizacionSegundos"] = "300", ["Ubicacion:VelocidadPromedioKmH"] = "45.5" }));
    var c = await service.ConsultarAsync(ServicioId);
    return c.Parametros is { PeriodicidadSegundos: 30, UmbralDesactualizacionSegundos: 300, VelocidadPromedioKmH: 45.5, ToleranciaDemoraMinutos: 5 };
});
await Prueba("S5 parámetros inválidos o ausentes detienen el arranque", () =>
{
    var invalidos = new[]
    {
        new Dictionary<string, string?> { ["Ubicacion:PeriodicidadSegundos"] = "0" },
        new Dictionary<string, string?> { ["Ubicacion:UmbralDesactualizacionSegundos"] = null },
        new Dictionary<string, string?> { ["Ubicacion:VelocidadPromedioKmH"] = "0" },
        new Dictionary<string, string?> { ["Ubicacion:ToleranciaDemoraMinutos"] = "-1" },
        new Dictionary<string, string?> { ["Ubicacion:Destinos:Colonia:Latitud"] = "-91" },
    };
    return Task.FromResult(invalidos.All(c => { try { Parametros(c); return false; } catch (InvalidOperationException) { return true; } }));
});
await Prueba("S5 appsettings.json de la API define la sección Ubicacion válida", () =>
{
    var ruta = Path.Combine(Directory.GetCurrentDirectory(), "src/Api/API-Berruti/API-Berruti/appsettings.json");
    var p = ParametrosUbicacion.Desde(new ConfigurationBuilder().AddJsonFile(ruta).Build());
    return Task.FromResult(p.Destinos.ContainsKey("Colonia") && p.Destinos.ContainsKey("Radial de Conchillas"));
});

// MVP-006 L25: las listas de ubicación muestran los servicios de hoy (hora de Uruguay) o, si no hay, los del próximo día con servicios.
static ServicioUbicacionDto Srv(string id, DateTime salida) => new()
    { Id = id, Origen = "A", Destino = "B", Salida = salida, Llegada = salida.AddHours(1) };
// Ahora = 2026-11-11 09:00 en Uruguay. Hoy ya trae SV-COLONIA (08:45) y SV-SIN-DESTINO (08:00).
(RepositorioMemoria, RelojFijo, UbicacionService) CrearL25(params ServicioUbicacionDto[] extra)
{
    var (repo, reloj, service) = Crear();
    repo.Servicios.AddRange(extra);
    return (repo, reloj, service);
}
static string Ids(PaginaServiciosUbicacionDto p) => string.Join(",", p.Items.Select(s => s.Id));
await Prueba("L25 lista del pasajero: solo los servicios de hoy, ordenados por salida; no ayer ni mañana", async () =>
{
    var (_, _, service) = CrearL25(Srv("AYER", new DateTime(2026, 11, 10, 9, 0, 0)), Srv("HOY-TARDE", new DateTime(2026, 11, 11, 23, 30, 0)),
        Srv("MANANA", new DateTime(2026, 11, 12, 6, 0, 0)));
    return Ids(await service.ListarServiciosAsync(1, 50)) == "SV-SIN-DESTINO,SV-COLONIA,HOY-TARDE";
});
await Prueba("L25 lista del pasajero: sin servicios hoy, devuelve solo los del próximo día con servicios", async () =>
{
    var (repo, _, service) = CrearL25(Srv("AYER", new DateTime(2026, 11, 10, 9, 0, 0)), Srv("D13-B", new DateTime(2026, 11, 13, 18, 0, 0)),
        Srv("D13-A", new DateTime(2026, 11, 13, 7, 0, 0)), Srv("D15", new DateTime(2026, 11, 15, 7, 0, 0)));
    repo.Servicios.RemoveAll(s => s.Id is ServicioId or ServicioSinDestino);
    return Ids(await service.ListarServiciosAsync(1, 50)) == "D13-A,D13-B";
});
await Prueba("L25 lista del pasajero: nada hoy ni después (solo pasado o vacío) devuelve vacío", async () =>
{
    var (repo, _, service) = CrearL25(Srv("AYER", new DateTime(2026, 11, 10, 9, 0, 0)));
    repo.Servicios.RemoveAll(s => s.Id is ServicioId or ServicioSinDestino);
    var soloPasado = await service.ListarServiciosAsync(1, 50);
    repo.Servicios.Clear();
    return soloPasado.Total == 0 && soloPasado.Items.Count == 0 && (await service.ListarServiciosAsync(1, 50)).Total == 0;
});
await Prueba("L25 lista del cobrador: hoy y solo asignados; no ajenos ni de otros días", async () =>
{
    var (repo, _, service) = CrearL25(Srv("HOY-AJENO", new DateTime(2026, 11, 11, 7, 0, 0)), Srv("MANANA-PROPIO", new DateTime(2026, 11, 12, 7, 0, 0)));
    repo.Asignaciones.Add(("US-2", "MANANA-PROPIO"));
    return Ids(await service.ListarServiciosAsignadosAsync(Cobrador, 1, 50)) == "SV-SIN-DESTINO,SV-COLONIA"
        && (await service.ListarServiciosAsignadosAsync(OtroCobrador, 1, 50)).Total == 0;
});
await Prueba("L25 lista del cobrador: sin asignados hoy, el próximo día con servicios asignados (ignora días con servicios ajenos)", async () =>
{
    var (repo, _, service) = CrearL25(Srv("D12-AJENO", new DateTime(2026, 11, 12, 7, 0, 0)), Srv("D14-B", new DateTime(2026, 11, 14, 9, 0, 0)),
        Srv("D14-A", new DateTime(2026, 11, 14, 6, 0, 0)), Srv("D16", new DateTime(2026, 11, 16, 6, 0, 0)));
    repo.Servicios.RemoveAll(s => s.Id is ServicioId or ServicioSinDestino);
    repo.Asignaciones.Clear();
    foreach (var id in new[] { "D14-A", "D14-B", "D16" }) repo.Asignaciones.Add(("US-2", id));
    var asignados = await service.ListarServiciosAsignadosAsync(Cobrador, 1, 50);
    return Ids(asignados) == "D14-A,D14-B" && (await service.ListarServiciosAsignadosAsync(OtroCobrador, 1, 50)).Total == 0;
});
await Prueba("L25 lista del cobrador: nada asignado hoy ni después devuelve vacío", async () =>
{
    var (repo, _, service) = CrearL25(Srv("AYER", new DateTime(2026, 11, 10, 9, 0, 0)));
    repo.Asignaciones.Clear();
    repo.Asignaciones.Add(("US-2", "AYER"));
    return (await service.ListarServiciosAsignadosAsync(Cobrador, 1, 50)).Total == 0;
});
await Prueba("L25 medianoche de Uruguay: 23:59:59 sigue siendo hoy y 00:00:00 ya es el día siguiente (no la medianoche UTC)", async () =>
{
    var (_, reloj, service) = CrearL25(Srv("D12", new DateTime(2026, 11, 12, 0, 0, 0)));
    reloj.Avanzar(TimeSpan.FromHours(11.5)); // 11/11 23:30Z = 20:30 en Uruguay
    var antesUtc = Ids(await service.ListarServiciosAsync(1, 50));
    reloj.Avanzar(TimeSpan.FromHours(3) + TimeSpan.FromMinutes(29) + TimeSpan.FromSeconds(59)); // 12/11 02:59:59Z = 11/11 23:59:59 UY
    var ultimoSegundo = Ids(await service.ListarServiciosAsync(1, 50));
    reloj.Avanzar(TimeSpan.FromSeconds(1)); // 12/11 03:00:00Z = 12/11 00:00:00 UY
    var nuevoDia = Ids(await service.ListarServiciosAsync(1, 50));
    return antesUtc == "SV-SIN-DESTINO,SV-COLONIA" && ultimoSegundo == "SV-SIN-DESTINO,SV-COLONIA" && nuevoDia == "D12";
});
await Prueba("L25 UTC ya en el día siguiente pero Uruguay no: sigue mostrando hoy de Uruguay", async () =>
{
    var (_, reloj, service) = CrearL25(Srv("D12", new DateTime(2026, 11, 12, 8, 0, 0)));
    reloj.Avanzar(TimeSpan.FromHours(14)); // 12/11 02:00Z = 11/11 23:00 UY
    return Ids(await service.ListarServiciosAsync(1, 50)) == "SV-SIN-DESTINO,SV-COLONIA";
});

await Prueba("L25 + FIN-017: el respaldo al próximo día con servicios también se pagina (total del día elegido)", async () =>
{
    var (repo, _, service) = CrearL25(Srv("D13-C", new DateTime(2026, 11, 13, 9, 0, 0)), Srv("D13-B", new DateTime(2026, 11, 13, 8, 0, 0)),
        Srv("D13-A", new DateTime(2026, 11, 13, 7, 0, 0)), Srv("D15", new DateTime(2026, 11, 15, 7, 0, 0)));
    repo.Servicios.RemoveAll(s => s.Id is ServicioId or ServicioSinDestino);
    repo.Asignaciones.Clear();
    foreach (var id in new[] { "D13-A", "D13-B", "D13-C", "D15" }) repo.Asignaciones.Add(("US-2", id));
    var p1 = await service.ListarServiciosAsync(1, 2);
    var p2 = await service.ListarServiciosAsync(2, 2);
    var c1 = await service.ListarServiciosAsignadosAsync(Cobrador, 1, 2);
    var c2 = await service.ListarServiciosAsignadosAsync(Cobrador, 2, 2);
    return Ids(p1) == "D13-A,D13-B" && Ids(p2) == "D13-C" && p1.Total == 3 && p2.Total == 3
        && Ids(c1) == "D13-A,D13-B" && Ids(c2) == "D13-C" && c1.Total == 3 && c2.Total == 3;
});
await Prueba("L25 + FIN-017: hoy con servicios, una página posterior a la última no salta al próximo día", async () =>
{
    var (_, _, service) = CrearL25(Srv("MANANA", new DateTime(2026, 11, 12, 6, 0, 0)));
    var vacia = await service.ListarServiciosAsync(5, 10);
    return vacia.Items.Count == 0 && vacia.Total == 2;
});

await Prueba("S11 appsettings.json tiene coordenadas de destino para todas las paradas del catálogo (aproximadas, en Uruguay)", () =>
{
    var raiz = Directory.GetCurrentDirectory();
    var p = ParametrosUbicacion.Desde(new ConfigurationBuilder().AddJsonFile(Path.Combine(raiz, "src/Api/API-Berruti/API-Berruti/appsettings.json")).Build());
    var catalogo = API_Berruti.Data.Catalogo.HorariosPublicados.Leer(File.ReadAllText(Path.Combine(raiz, "src/Api/API-Berruti/API-Berruti/Data/Catalogo/horarios-invierno-2026.json")));
    var paradas = (catalogo.Bloques ?? []).SelectMany(b => b.Rutas ?? []).SelectMany(r => r.Paradas ?? []).ToHashSet(StringComparer.Ordinal);
    var enUruguay = p.Destinos.Values.All(c => c.Latitud is > -35.0 and < -30.0 && c.Longitud is > -59.0 and < -53.0);
    var existentes = p.Destinos["Colonia"] == new Coordenada(-34.4626, -57.84) && p.Destinos["Radial de Conchillas"] == new Coordenada(-34.2370, -58.0310);
    return Task.FromResult(paradas.Count == 10 && paradas.All(p.Destinos.ContainsKey) && p.Destinos.Keys.All(paradas.Contains)
        && p.Destinos.Values.Distinct().Count() == p.Destinos.Count && enUruguay && existentes);
});

// RN-12: roles exigidos por endpoint y traducción HTTP del controlador.
await Prueba("RN-12 publicación y servicios asignados exigen Cobrador; consultas exigen Pasajero", () =>
{
    string? Rol(string metodo) => typeof(UbicacionController).GetMethod(metodo)!.GetCustomAttribute<AuthorizeAttribute>()?.Roles;
    var clase = typeof(UbicacionController).GetCustomAttributes<AllowAnonymousAttribute>().Any();
    var anonimos = typeof(UbicacionController).GetMethods().Any(m => m.GetCustomAttribute<AllowAnonymousAttribute>() != null);
    return Task.FromResult(!clase && !anonimos && Rol(nameof(UbicacionController.Publicar)) == "Cobrador"
        && Rol(nameof(UbicacionController.ListarAsignados)) == "Cobrador"
        && Rol(nameof(UbicacionController.ListarServicios)) == "Pasajero" && Rol(nameof(UbicacionController.Consultar)) == "Pasajero");
});
UbicacionController Controlador(IUbicacionService s, string? publico)
{
    var claims = publico == null ? Array.Empty<Claim>() : new[] { new Claim(ClaimTypes.NameIdentifier, publico), new Claim(ClaimTypes.Role, "Cobrador") };
    return new UbicacionController(s) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer")) } } };
}
static int? Estado(IActionResult r) => r switch { ObjectResult o => o.StatusCode, StatusCodeResult s => s.StatusCode, ForbidResult => 403, _ => null };
await Prueba("HTTP publicación: 201 aceptada, 403 no asignado, 404 servicio, 400 incompleta, 401 sin identidad", async () =>
{
    var (repo, _, service) = Crear();
    var ok = (await Controlador(service, Cobrador).Publicar(ServicioId, Pos(-34.3m, -57.9m))).Result!;
    var noAsignado = (await Controlador(service, OtroCobrador).Publicar(ServicioId, Pos(-34.3m, -57.9m))).Result!;
    var inexistente = (await Controlador(service, Cobrador).Publicar("SV-NO-EXISTE", Pos(-34.3m, -57.9m))).Result!;
    var incompleta = (await Controlador(service, Cobrador).Publicar(ServicioId, Pos(null, null))).Result!;
    var anonimo = (await Controlador(service, null).Publicar(ServicioId, Pos(-34.3m, -57.9m))).Result!;
    return Estado(ok) == 201 && Estado(noAsignado) == 403 && Estado(inexistente) == 404 && Estado(incompleta) == 400
        && anonimo is UnauthorizedResult && repo.Posiciones.Count == 1;
});
await Prueba("HTTP listados: 200 con página, 400 por página/tamaño inválidos, 401 sin identidad y 403 sin usuario", async () =>
{
    var (_, _, service) = Crear();
    var asignados = (await Controlador(service, Cobrador).ListarAsignados(1, 10)).Result!;
    var pasajero = (await Controlador(service, Cobrador).ListarServicios(1, 10)).Result!;
    var paginaInvalida = (await Controlador(service, Cobrador).ListarAsignados(0, 10)).Result!;
    var tamanoInvalido = (await Controlador(service, Cobrador).ListarServicios(1, 51)).Result!;
    var anonimo = (await Controlador(service, null).ListarAsignados(1, 10)).Result!;
    var sinUsuario = (await Controlador(service, "publico-inexistente").ListarAsignados(1, 10)).Result!;
    return Estado(asignados) == 200 && (asignados as ObjectResult)?.Value is PaginaServiciosUbicacionDto { Total: 2 }
        && Estado(pasajero) == 200 && (pasajero as ObjectResult)?.Value is PaginaServiciosUbicacionDto { Total: 2, Pagina: 1, Tamano: 10 }
        && Estado(paginaInvalida) == 400 && Estado(tamanoInvalido) == 400
        && anonimo is UnauthorizedResult && Estado(sinUsuario) == 403;
});
await Prueba("HTTP consulta: 200 existente y 404 inexistente", async () =>
{
    var (_, _, service) = Crear();
    var ok = (await Controlador(service, Cobrador).Consultar(ServicioId)).Result!;
    var no = (await Controlador(service, Cobrador).Consultar("SV-NO-EXISTE")).Result!;
    return Estado(ok) == 200 && no is NotFoundResult;
});

// FIN-029: mapa público de los viajes en curso. Reloj: 12:00 UTC = 09:00 en Uruguay; SV-COLONIA (08:45-10:00) está en curso
// y SV-SIN-DESTINO (08:00-08:30) ya terminó.
PosicionRecibida Posicion(string servicioId, decimal lat, decimal lon, DateTime recibidaUtc) =>
    new() { UsuarioId = "US-2", ServicioId = servicioId, Latitud = lat, Longitud = lon, RecibidaUtc = recibidaUtc };
var ahoraUtc = ahoraInicial.UtcDateTime;
await Prueba("FIN-029 S1 un marcador por servicio en curso con posición reciente, con servicio y ruta", async () =>
{
    var (repo, _, service) = Crear();
    repo.Rutas[ServicioId] = "Ombues → Colonia, por Radial";
    repo.Servicios.Add(new ServicioUbicacionDto { Id = "SV-FUTURO", Origen = "Ombues", Destino = "Colonia",
        Salida = new DateTime(2026, 11, 11, 9, 30, 0), Llegada = new DateTime(2026, 11, 11, 11, 0, 0) });
    repo.Posiciones.Add(Posicion(ServicioId, -34.3m, -57.9m, ahoraUtc.AddSeconds(-10)));
    repo.Posiciones.Add(Posicion(ServicioSinDestino, -34.1m, -57.8m, ahoraUtc.AddSeconds(-5)));
    repo.Posiciones.Add(Posicion("SV-FUTURO", -34.0m, -57.7m, ahoraUtc.AddSeconds(-5)));
    var viajes = await service.ListarViajesEnCursoAsync();
    return viajes.Count == 1 && viajes[0] is { ServicioId: ServicioId, Ruta: "Ombues → Colonia, por Radial", Origen: "Radial de Conchillas",
        Destino: "Colonia", Latitud: -34.3m, Longitud: -57.9m, AntiguedadSegundos: 10 }
        && viajes[0].Salida == new DateTime(2026, 11, 11, 8, 45, 0) && viajes[0].Llegada == new DateTime(2026, 11, 11, 10, 0, 0);
});
await Prueba("FIN-029 S1 sin ruta del catálogo se identifica por origen y destino; varios servicios ordenados por salida", async () =>
{
    var (repo, _, service) = Crear();
    repo.Servicios.Add(new ServicioUbicacionDto { Id = "SV-TEMPRANO", Origen = "Ombues", Destino = "Colonia",
        Salida = new DateTime(2026, 11, 11, 8, 0, 0), Llegada = new DateTime(2026, 11, 11, 9, 0, 0) });
    repo.Rutas["SV-TEMPRANO"] = "Ombues → Colonia";
    repo.Posiciones.Add(Posicion(ServicioId, -34.3m, -57.9m, ahoraUtc));
    repo.Posiciones.Add(Posicion("SV-TEMPRANO", -34.2m, -57.6m, ahoraUtc));
    var viajes = await service.ListarViajesEnCursoAsync();
    return viajes.Select(v => v.ServicioId).SequenceEqual(["SV-TEMPRANO", ServicioId])
        && viajes[1].Ruta == "Radial de Conchillas → Colonia" && viajes[0].Ruta == "Ombues → Colonia";
});
await Prueba("FIN-029 S2 sin posición o con posición desactualizada no hay marcador; 120 s todavía es reciente", async () =>
{
    var (repo, reloj, service) = Crear();
    var sinPosicion = await service.ListarViajesEnCursoAsync();
    repo.Posiciones.Add(Posicion(ServicioId, -34.3m, -57.9m, ahoraUtc));
    reloj.Avanzar(TimeSpan.FromSeconds(120));
    var enElLimite = await service.ListarViajesEnCursoAsync();
    reloj.Avanzar(TimeSpan.FromSeconds(1));
    var desactualizada = await service.ListarViajesEnCursoAsync();
    return sinPosicion.Count == 0 && enElLimite.Count == 1 && enElLimite[0].AntiguedadSegundos == 120 && desactualizada.Count == 0;
});
await Prueba("FIN-029 S4 la nueva posición reemplaza a la anterior (el marcador se mueve)", async () =>
{
    var (repo, reloj, service) = Crear();
    await service.PublicarAsync(Cobrador, ServicioId, Pos(-34.3m, -57.9m));
    var antes = await service.ListarViajesEnCursoAsync();
    reloj.Avanzar(TimeSpan.FromSeconds(30));
    await service.PublicarAsync(Cobrador, ServicioId, Pos(-34.35m, -57.85m));
    var despues = await service.ListarViajesEnCursoAsync();
    return antes is [{ Latitud: -34.3m, Longitud: -57.9m }] && despues is [{ Latitud: -34.35m, Longitud: -57.85m, AntiguedadSegundos: 0 }];
});
await Prueba("FIN-029 en curso incluye los bordes: sale ahora o llega ahora", async () =>
{
    var (repo, _, service) = Crear();
    repo.Servicios.Add(new ServicioUbicacionDto { Id = "SV-SALE-AHORA", Origen = "Ombues", Destino = "Colonia",
        Salida = new DateTime(2026, 11, 11, 9, 0, 0), Llegada = new DateTime(2026, 11, 11, 10, 0, 0) });
    repo.Servicios.Add(new ServicioUbicacionDto { Id = "SV-LLEGA-AHORA", Origen = "Ombues", Destino = "Colonia",
        Salida = new DateTime(2026, 11, 11, 8, 0, 0), Llegada = new DateTime(2026, 11, 11, 9, 0, 0) });
    repo.Posiciones.Add(Posicion("SV-SALE-AHORA", -34.3m, -57.9m, ahoraUtc));
    repo.Posiciones.Add(Posicion("SV-LLEGA-AHORA", -34.3m, -57.9m, ahoraUtc));
    var ids = (await service.ListarViajesEnCursoAsync()).Select(v => v.ServicioId).ToHashSet();
    return ids.SetEquals(["SV-SALE-AHORA", "SV-LLEGA-AHORA"]);
});
await Prueba("FIN-029 S3 el endpoint es público y no expone al cobrador, pasajeros ni compras", async () =>
{
    var (repo, _, service) = Crear();
    await service.PublicarAsync(Cobrador, ServicioId, Pos(-34.3m, -57.9m));
    var anonimo = typeof(MapaPublicoController).GetCustomAttributes<AllowAnonymousAttribute>().Any()
        && !typeof(MapaPublicoController).GetCustomAttributes<AuthorizeAttribute>().Any()
        && typeof(MapaPublicoController).GetMethods().All(m => m.GetCustomAttribute<AuthorizeAttribute>() == null);
    var campos = typeof(ViajeEnCursoDto).GetProperties().Select(p => p.Name).ToHashSet();
    var permitidos = new[] { "ServicioId", "Ruta", "Origen", "Destino", "Salida", "Llegada", "Latitud", "Longitud", "AntiguedadSegundos" };
    var controlador = new MapaPublicoController(service)
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
    };
    var resultado = (await controlador.ListarViajes()).Result!;
    var json = System.Text.Json.JsonSerializer.Serialize((resultado as ObjectResult)?.Value);
    return anonimo && campos.SetEquals(permitidos) && Estado(resultado) == 200
        && json.Contains(ServicioId) && !json.Contains("US-2") && !json.Contains(Cobrador)
        && !json.Contains("Usuario", StringComparison.OrdinalIgnoreCase) && !json.Contains("Compra", StringComparison.OrdinalIgnoreCase);
});

Console.WriteLine($"{pruebas - fallos}/{pruebas} pruebas de geolocalización aprobadas.");
return fallos == 0 ? 0 : 1;

sealed class RelojFijo(DateTimeOffset inicio) : TimeProvider
{
    private DateTimeOffset _ahora = inicio;
    public void Avanzar(TimeSpan lapso) => _ahora += lapso;
    public override DateTimeOffset GetUtcNow() => _ahora;
}

sealed class RepositorioMemoria : IUbicacionRepository
{
    public Dictionary<string, string> Usuarios { get; } = new();
    public List<ServicioUbicacionDto> Servicios { get; } = new();
    public List<(string UsuarioId, string ServicioId)> Asignaciones { get; } = new();
    public List<PosicionRecibida> Posiciones { get; } = new();
    // Nombre de la ruta del catálogo por servicio; los que no figuran no tienen salida del catálogo.
    public Dictionary<string, string> Rutas { get; } = new();
    private readonly List<PosicionRecibida> _pendientes = new();
    public int Guardados { get; private set; }

    public Task<string?> BuscarUsuarioIdPorPublicoAsync(string identificadorPublico) => Task.FromResult(Usuarios.GetValueOrDefault(identificadorPublico));
    public Task<ServicioUbicacionDto?> BuscarServicioAsync(string servicioId) => Task.FromResult(Servicios.FirstOrDefault(s => s.Id == servicioId));
    public Task<PaginaServiciosUbicacionDto> ListarServiciosAsync(DateTime desde, DateTime hasta, int pagina, int tamano) =>
        Task.FromResult(Paginar(Servicios.AsQueryable(), desde, hasta, pagina, tamano));
    public Task<PaginaServiciosUbicacionDto> ListarServiciosAsignadosAsync(string usuarioId, DateTime desde, DateTime hasta, int pagina, int tamano) =>
        Task.FromResult(Paginar(Servicios.Where(s => Asignaciones.Contains((usuarioId, s.Id))).AsQueryable(), desde, hasta, pagina, tamano));
    public Task<DateTime?> BuscarProximaSalidaAsync(DateTime desde, string? usuarioId) =>
        Task.FromResult(Servicios.Where(s => s.Salida >= desde && (usuarioId == null || Asignaciones.Contains((usuarioId, s.Id))))
            .Select(s => (DateTime?)s.Salida).Min());
    private static PaginaServiciosUbicacionDto Paginar(IQueryable<ServicioUbicacionDto> fuente, DateTime desde, DateTime hasta, int pagina, int tamano)
    {
        // Usa el mismo filtro y orden que el repositorio EF.
        var delRango = fuente.SalenEntre(desde, hasta);
        var total = delRango.Count();
        var salto = PaginacionServicios.Saltar(pagina, tamano, total);
        return new PaginaServiciosUbicacionDto
        {
            Items = salto is null ? new List<ServicioUbicacionDto>() : delRango.Skip(salto.Value).Take(tamano).ToList(),
            Total = total, Pagina = pagina, Tamano = tamano
        };
    }
    public Task<bool> EstaAsignadoAsync(string usuarioId, string servicioId) => Task.FromResult(Asignaciones.Contains((usuarioId, servicioId)));
    public Task<PosicionRecibida?> BuscarUltimaPosicionAsync(string servicioId) =>
        Task.FromResult(Posiciones.Where(p => p.ServicioId == servicioId).OrderByDescending(p => p.RecibidaUtc).FirstOrDefault());
    public Task<List<ViajeEnCursoDto>> ListarServiciosEnCursoAsync(DateTime ahoraLocal) =>
        Task.FromResult(Servicios.Where(s => s.Salida <= ahoraLocal && s.Llegada >= ahoraLocal).OrderBy(s => s.Salida).ThenBy(s => s.Id, StringComparer.Ordinal)
            .Select(s => new ViajeEnCursoDto { ServicioId = s.Id, Ruta = Rutas.GetValueOrDefault(s.Id) ?? $"{s.Origen} → {s.Destino}",
                Origen = s.Origen, Destino = s.Destino, Salida = s.Salida, Llegada = s.Llegada }).ToList());
    public Task<List<PosicionRecibida>> ListarPosicionesDesdeAsync(IReadOnlyCollection<string> servicioIds, DateTime desdeUtc) =>
        Task.FromResult(Posiciones.Where(p => servicioIds.Contains(p.ServicioId) && p.RecibidaUtc >= desdeUtc).ToList());
    public Task AgregarPosicionAsync(PosicionRecibida posicion) { _pendientes.Add(posicion); return Task.CompletedTask; }
    public Task GuardarAsync() { Posiciones.AddRange(_pendientes); _pendientes.Clear(); Guardados++; return Task.CompletedTask; }
}
