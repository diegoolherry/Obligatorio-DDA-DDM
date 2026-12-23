using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using API_Berruti.Data;
using API_Berruti.Controllers.Operational;
using API_Berruti.DTOs.Authentication;
using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Operational;
using API_Berruti.Security.Authentication;
using API_Berruti.Services.Location;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MySql.EntityFrameworkCore.Extensions;

// MVP-006 T2a: pruebas deterministas, sin MySQL. El servicio, el controller y la búsqueda de itinerarios (MVP-003) son
// los reales; el repositorio de abonos es un doble en memoria que emula la clave única y el reemplazo condicional.
// El esquema (CHECK, FK, índices únicos) y la transacción real los define el modelo EF y el script de la migración;
// no se ejecutan contra MySQL aquí.
var comprobaciones = 0;
var fallos = 0;
void Verificar(bool condicion, string nombre)
{
    comprobaciones++;
    if (condicion) Console.WriteLine($"PASS: {nombre}");
    else { fallos++; Console.Error.WriteLine($"FAIL: {nombre}"); }
}

async Task Caso(string nombre, Func<Task> cuerpo)
{
    try { await cuerpo(); }
    catch (Exception error)
    {
        comprobaciones++;
        fallos++;
        Console.Error.WriteLine($"FAIL: {nombre} ({error.GetType().Name}: {error.Message})");
    }
}

async Task<Exception?> Capturar(Func<Task> accion)
{
    try { await accion(); return null; }
    catch (Exception error) { return error; }
}

var production = new DemoSeedEnvironment("Production");
var development = new DemoSeedEnvironment("Development");
Verificar(!SeedDemostracion2027.ArgumentosValidos([SeedDemostracion2027.Argumento], production)
    && SeedDemostracion2027.ArgumentosValidos([SeedDemostracion2027.ArgumentoProduccion], production),
    "FIN-028: Production exige el argumento confirmado exacto");
Verificar(SeedDemostracion2027.ArgumentosValidos([SeedDemostracion2027.Argumento], development)
    && !SeedDemostracion2027.ArgumentosValidos([SeedDemostracion2027.ArgumentoProduccion], development),
    "FIN-028: entornos no productivos conservan el argumento base y rechazan el confirmado");
string[][] argumentosInvalidos =
[
    [SeedDemostracion2027.ArgumentoProduccion, "--extra"], ["--sembrar-demo-2027-typo"],
    [SeedDemostracion2027.Argumento, SeedDemostracion2027.Argumento],
    [SeedDemostracion2027.Argumento, ReinicioLocal.Argumento],
    [SeedDemostracion2027.ArgumentoProduccion, "--inicializar-despliegue"]
];
Verificar(!SeedDemostracion2027.SeSolicito([]) && !SeedDemostracion2027.ArgumentosValidos([], production)
    && argumentosInvalidos.All(argumentos => SeedDemostracion2027.SeSolicito(argumentos)
    && !SeedDemostracion2027.ArgumentosValidos(argumentos, production)),
    "FIN-028: argumentos vacíos, extra, mal escritos, duplicados o mezclados se rechazan");
var rechazoSinServicios = await SeedDemostracion2027.EjecutarAsync(null!, production, [SeedDemostracion2027.Argumento]);
Verificar(rechazoSinServicios == 2, "FIN-028: el rechazo en Production ocurre antes de resolver servicios o DB");

// Reloj: 2026-11-29 15:00 UTC = 12:00 en Montevideo (UTC-3), mes en curso 2026-11.
var ahora = new DateTime(2026, 11, 29, 15, 0, 0, DateTimeKind.Utc);
var zona = TimeZoneInfo.FindSystemTimeZoneById("America/Montevideo");
var parametros = new ParametrosUbicacion { ZonaHoraria = zona };

const string Ombues = "parada-ombues", Radial = "parada-radial", Colonia = "parada-colonia", Lejana = "parada-sin-servicio";
const string T1 = "tramo-ombues-radial", T2 = "tramo-radial-colonia", T3 = "tramo-ombues-colonia-directo";
const string R1 = "tramo-radial-ombues", R2 = "tramo-colonia-radial", R3 = "tramo-colonia-ombues-directo";
const string CorreoPasajero1 = "pasajero1@example.test", CorreoPasajero2 = "pasajero2@example.test", CorreoCobrador = "cobrador@example.test";
const string Publico1 = "pasajero-publico-1", Publico2 = "pasajero-publico-2", PublicoCobrador = "cobrador-publico-1", PublicoAdmin = "admin-publico-1";

FakeAbonosRepository NuevoRepo()
{
    var repo = new FakeAbonosRepository();
    repo.Paradas[Ombues] = "Ombúes"; repo.Paradas[Radial] = "Radial de Conchillas"; repo.Paradas[Colonia] = "Colonia"; repo.Paradas[Lejana] = "Sin servicio";
    repo.Usuarios.Add(new("US-1", Publico1, CorreoPasajero1, "Pasajero"));
    repo.Usuarios.Add(new("US-2", Publico2, CorreoPasajero2, "Pasajero"));
    repo.Usuarios.Add(new("US-3", PublicoCobrador, CorreoCobrador, "Cobrador"));
    repo.Usuarios.Add(new("US-4", PublicoAdmin, "admin@example.test", "Administrador"));
    return repo;
}

await Caso("U4 controller actor required", async () =>
{
    var falso = new ServicioAbonosControllerFalso();
    var controller = new AbonosAdministracionController(falso)
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
    };
    var respuesta = await controller.Suspender("asignacion-demo");
    Verificar(respuesta.Result is UnauthorizedResult && falso.Llamadas == 0,
        "U4: la mutación administrativa sin ClaimTypes.NameIdentifier devuelve 401 antes del service");
    controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, PublicoAdmin)], "U4Tests"));
    _ = await controller.Suspender("asignacion-demo");
    Verificar(falso.Actor == PublicoAdmin && falso.Llamadas == 1,
        "U4: el actor reenviado al service proviene de ClaimTypes.NameIdentifier");
});

await Caso("U4 successful operations are audited", async () =>
{
    var repo = NuevoRepo();
    var service = NuevoServicio(repo, new RelojPrueba(ahora));
    var asignada = await service.AsignarAsync(Pedido(), PublicoAdmin);
    Verificar(repo.Auditorias.Count == 1 && repo.Auditorias[0].Accion == "asignar_abonos"
        && repo.Auditorias[0].ActorPublico == PublicoAdmin && repo.Auditorias[0].ObjetivoPublico == Publico1
        && repo.Auditorias[0].FechaUtc == ahora && repo.Auditorias[0].FechaUtc.Kind == DateTimeKind.Utc,
        "U4: asignar registra actor autenticado, pasajero público, acción y fecha UTC");

    var renovada = await service.RenovarAsync(asignada.Id, Renov(12), PublicoAdmin);
    await service.SuspenderAsync(renovada.Id, PublicoAdmin);
    await service.SuspenderAsync(renovada.Id, PublicoAdmin);
    await service.ReactivarAsync(renovada.Id, PublicoAdmin);
    await service.ReactivarAsync(renovada.Id, PublicoAdmin);
    Verificar(repo.Auditorias.Select(a => a.Accion).SequenceEqual(
        ["asignar_abonos", "renovar_abonos", "suspender_abonos", "reactivar_abonos"]),
        "U4: renovar, suspender y reactivar registran eventos, pero repetir el estado no duplica auditoría");
    Verificar(repo.Auditorias.All(a => a.ActorPublico == PublicoAdmin && a.ObjetivoPublico == Publico1
        && !a.Detalle.Contains("qr", StringComparison.OrdinalIgnoreCase)),
        "U4: todos los eventos atribuyen el actor, usan objetivo público y omiten QR");
});

AbonosService NuevoServicio(FakeAbonosRepository repo, RelojPrueba reloj, FakeBusquedaItinerarios? busqueda = null) =>
    new(repo, new ItinerariosService(busqueda ?? NuevaBusqueda(), reloj, parametros), reloj, parametros);

FakeBusquedaItinerarios NuevaBusqueda() => new(
    paradas: [(Ombues, "Ombúes"), (Radial, "Radial de Conchillas"), (Colonia, "Colonia"), (Lejana, "Sin servicio")],
    tramos: [(T1, Ombues, Radial), (T2, Radial, Colonia), (T3, Ombues, Colonia)],
    // Ombúes→Radial 08:00–08:30, Radial→Colonia 08:45–10:00 (transbordo de 15 min), Ombúes→Colonia directo 09:00–11:00.
    plantillas: [(T1, new TimeSpan(8, 0, 0), TimeSpan.FromMinutes(30)), (T2, new TimeSpan(8, 45, 0), TimeSpan.FromMinutes(75)), (T3, new TimeSpan(9, 0, 0), TimeSpan.FromHours(2))]);

// Con los tramos de vuelta (mismas paradas, sentido contrario) para probar que el sentido no cambia el itinerario.
FakeBusquedaItinerarios BusquedaConReversos() => new(
    paradas: [(Ombues, "Ombúes"), (Radial, "Radial de Conchillas"), (Colonia, "Colonia"), (Lejana, "Sin servicio")],
    tramos: [(T1, Ombues, Radial), (T2, Radial, Colonia), (T3, Ombues, Colonia), (R1, Radial, Ombues), (R2, Colonia, Radial), (R3, Colonia, Ombues)],
    plantillas: [(T1, new TimeSpan(8, 0, 0), TimeSpan.FromMinutes(30)), (T2, new TimeSpan(8, 45, 0), TimeSpan.FromMinutes(75)), (T3, new TimeSpan(9, 0, 0), TimeSpan.FromHours(2)),
        (R2, new TimeSpan(8, 0, 0), TimeSpan.FromMinutes(75)), (R1, new TimeSpan(9, 30, 0), TimeSpan.FromMinutes(30)), (R3, new TimeSpan(9, 0, 0), TimeSpan.FromHours(2))]);

AsignarAbonosRequestDto Pedido(string correo = CorreoPasajero1, string origen = Ombues, string destino = Colonia,
    string[]? tramos = null, string mes = "2026-12", int unidades = 20) =>
    new() { CorreoPasajero = correo, OrigenId = origen, DestinoId = destino, TramoIds = (tramos ?? [T1, T2]).ToList(), Mes = mes, Unidades = unidades };

RenovarAbonosRequestDto Renov(int unidades, string mes = "2026-12") => new() { Mes = mes, Unidades = unidades };

// MySqlException no tiene constructor público: se crea por reflexión con el número de error de MySQL.
Exception ErrorMySql(string mensaje, int numero) => (Exception)typeof(MySql.Data.MySqlClient.MySqlException)
    .GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, [typeof(string), typeof(int)])!.Invoke([mensaje, numero]);

// Rechazo: el tipo de excepción esperado y la base idéntica a la de antes.
async Task<bool> Rechaza<TExcepcion>(FakeAbonosRepository repo, Func<Task> accion) where TExcepcion : Exception
{
    var antes = repo.Estado();
    var error = await Capturar(accion);
    return error is TExcepcion && repo.Estado() == antes;
}

// ---------- opciones de itinerario (reutiliza MVP-003) ----------
await Caso("opciones", async () =>
{
    var busqueda = NuevaBusqueda();
    var servicio = NuevoServicio(NuevoRepo(), new RelojPrueba(ahora), busqueda);
    var opciones = await servicio.ListarOpcionesAsync(Ombues, Colonia, "2026-12");
    Verificar(opciones.Count == 2, "opciones: Ombúes→Colonia ofrece el directo y el de un transbordo");
    Verificar(opciones[0].Tramos.Select(t => t.TramoId).SequenceEqual([T3]) && opciones[0].Transbordo is null,
        "opciones: primero el directo (un tramo, sin transbordo)");
    Verificar(opciones[1].Tramos.Select(t => t.TramoId).SequenceEqual([T1, T2]) && opciones[1].Transbordo?.Id == Radial
        && opciones[1].Transbordo!.Nombre == "Radial de Conchillas",
        "opciones: luego el de dos tramos con la parada de transbordo");
    var t1 = opciones[1].Tramos[0];
    var t2 = opciones[1].Tramos[1];
    Verificar(t1.Orden == 1 && t1.Origen.Id == Ombues && t1.Origen.Nombre == "Ombúes" && t1.Destino.Id == Radial
        && t2.Orden == 2 && t2.Origen.Id == Radial && t2.Destino.Id == Colonia && t2.Destino.Nombre == "Colonia",
        "opciones: cada tramo trae su par de paradas con nombre");
    Verificar(busqueda.ConsultasDeServicios > 0, "opciones: sale de la búsqueda de itinerarios existente (consulta servicios y tarifas)");

    var directo = await servicio.ListarOpcionesAsync(Ombues, Radial, "2026-12");
    Verificar(directo.Count == 1 && directo[0].Tramos.Count == 1, "opciones: un par directo ofrece un único itinerario de un tramo");

    var sinItinerario = await Capturar(() => servicio.ListarOpcionesAsync(Colonia, Ombues, "2026-12"));
    Verificar(sinItinerario is KeyNotFoundException, "opciones: sin itinerario entre las paradas → KeyNotFoundException (404)");
    var sinServicio = await Capturar(() => servicio.ListarOpcionesAsync(Ombues, Lejana, "2026-12"));
    Verificar(sinServicio is KeyNotFoundException, "opciones: una parada existente sin servicios tampoco tiene itinerario");
    Verificar(await Capturar(() => servicio.ListarOpcionesAsync(Ombues, Ombues, "2026-12")) is ArgumentException, "opciones: origen igual al destino → ArgumentException (400)");
    Verificar(await Capturar(() => servicio.ListarOpcionesAsync(null, Colonia, "2026-12")) is ArgumentException, "opciones: falta el origen → ArgumentException (400)");
    Verificar(await Capturar(() => servicio.ListarOpcionesAsync(Ombues, "no-existe", "2026-12")) is KeyNotFoundException, "opciones: parada inexistente → KeyNotFoundException (404)");
});

// ---------- S2: asignar crea un abono por tramo, mismas unidades, saldos independientes ----------
await Caso("S2", async () =>
{
    var repo = NuevoRepo();
    var servicio = NuevoServicio(repo, new RelojPrueba(ahora));
    var conjunto = await servicio.AsignarAsync(Pedido(unidades: 20));
    Verificar(conjunto.Abonos.Count == 2 && conjunto.Abonos.All(a => a.Iniciales == 20 && a.Saldo == 20),
        "S2: una asignación de 20 unidades sobre dos tramos crea dos abonos con 20 iniciales y saldo 20");
    Verificar(conjunto.Abonos[0].Orden == 1 && conjunto.Abonos[0].Origen.Id == Ombues && conjunto.Abonos[0].Destino.Id == Radial
        && conjunto.Abonos[1].Orden == 2 && conjunto.Abonos[1].Origen.Id == Radial && conjunto.Abonos[1].Destino.Id == Colonia,
        "S2: cada abono lleva el par de paradas de su tramo, en orden");
    Verificar(conjunto.Mes == "2026-12" && conjunto.VigenteDesde == new DateOnly(2026, 12, 1) && conjunto.VigenteHasta == new DateOnly(2026, 12, 31)
        && conjunto.Origen.Id == Ombues && conjunto.Destino.Id == Colonia && conjunto.CorreoPasajero == CorreoPasajero1
        && !conjunto.Suspendida && conjunto.Generacion == 1 && conjunto.Abonos.All(a => a.Estado == EstadoAbono.Activo),
        "S2: el conjunto cubre el mes calendario completo, nace activo y es del pasajero");
    Verificar(repo.Abonos.Count == 2 && repo.Asignaciones.Count == 1 && repo.Abonos.Select(a => a.QrOpaco).Distinct().Count() == 2
        && repo.Abonos.All(a => a.QrOpaco.Length == 64 && a.QrOpaco.All(char.IsAsciiHexDigit)),
        "S2: cada abono guarda su QR opaco único de 64 hexadecimales");
    Verificar(repo.Abonos.All(a => a.AsignacionId == repo.Asignaciones[0].Id) && repo.Asignaciones[0].PasajeroId == "US-1",
        "S2: los abonos están relacionados con un mismo conjunto del pasajero");

    // Saldos independientes: consumir en el primero no toca el segundo (el descuento atómico llega en T2b).
    repo.Abonos.Single(a => a.Orden == 1).Saldo = 17;
    var lista = await servicio.ListarPropiosAsync(Publico1);
    var abonos = lista.Conjuntos.Single().Abonos;
    Verificar(abonos[0].Saldo == 17 && abonos[1].Saldo == 20 && abonos.All(a => a.Iniciales == 20),
        "S2: el saldo de un abono es independiente del otro y las iniciales no cambian");

    var directo = await NuevoServicio(NuevoRepo(), new RelojPrueba(ahora)).AsignarAsync(Pedido(tramos: [T3], unidades: 5));
    Verificar(directo.Abonos.Count == 1 && directo.Abonos[0].Iniciales == 5, "S2b: un itinerario directo crea un solo abono");

    foreach (var unidades in new[] { 1, 60 })
    {
        var resultado = await NuevoServicio(NuevoRepo(), new RelojPrueba(ahora)).AsignarAsync(Pedido(unidades: unidades));
        Verificar(resultado.Abonos.All(a => a.Iniciales == unidades), $"S2b: {unidades} unidades está dentro del rango permitido");
    }
});

// ---------- reglas de validación: rechazo sin cambios ----------
await Caso("validaciones", async () =>
{
    var repo = NuevoRepo();
    var servicio = NuevoServicio(repo, new RelojPrueba(ahora));
    Verificar(await Rechaza<ArgumentException>(repo, () => servicio.AsignarAsync(Pedido(unidades: 0))), "S2b: 0 unidades → ArgumentException sin cambios");
    Verificar(await Rechaza<ArgumentException>(repo, () => servicio.AsignarAsync(Pedido(unidades: 61))), "S2b: 61 unidades → ArgumentException sin cambios");
    Verificar(await Rechaza<ArgumentException>(repo, () => servicio.AsignarAsync(Pedido(unidades: -3))), "S2b: unidades negativas → ArgumentException sin cambios");
    Verificar(await Rechaza<ArgumentException>(repo, () => servicio.AsignarAsync(Pedido(mes: "2026-10"))), "S2b: un mes pasado → ArgumentException sin cambios");
    Verificar(await Rechaza<ArgumentException>(repo, () => servicio.AsignarAsync(Pedido(mes: "2025-12"))), "S2b: el mismo mes de otro año pasado → ArgumentException sin cambios");
    Verificar(await Rechaza<ArgumentException>(repo, () => servicio.AsignarAsync(Pedido(mes: "diciembre"))), "S2b: un mes mal formado → ArgumentException sin cambios");
    Verificar(await Rechaza<ArgumentException>(repo, () => servicio.AsignarAsync(Pedido(mes: "2026-13"))), "S2b: mes 13 → ArgumentException sin cambios");
    Verificar(await Rechaza<ArgumentException>(repo, () => servicio.AsignarAsync(Pedido(correo: " "))), "S2b: correo vacío → ArgumentException sin cambios");
    Verificar(await Rechaza<ArgumentException>(repo, () => servicio.AsignarAsync(Pedido(tramos: []))), "S2b: sin itinerario elegido → ArgumentException sin cambios");
    Verificar(await Rechaza<ArgumentException>(repo, () => servicio.AsignarAsync(Pedido(tramos: [T2, T1]))), "S2b: los tramos en otro orden no son una opción → ArgumentException sin cambios");
    Verificar(await Rechaza<ArgumentException>(repo, () => servicio.AsignarAsync(Pedido(tramos: [T1]))), "S2b: un tramo suelto que no llega al destino no es una opción");
    Verificar(await Rechaza<ArgumentException>(repo, () => servicio.AsignarAsync(Pedido(tramos: [T1, "tramo-inventado"]))), "S2b: un tramo ajeno al catálogo no es una opción");
    Verificar(await Rechaza<KeyNotFoundException>(repo, () => servicio.AsignarAsync(Pedido(correo: "nadie@example.test"))), "S2b: pasajero inexistente → KeyNotFoundException sin cambios");
    Verificar(await Rechaza<KeyNotFoundException>(repo, () => servicio.AsignarAsync(Pedido(correo: CorreoCobrador))), "S2b: una cuenta que no es Pasajero → KeyNotFoundException sin cambios");
    Verificar(await Rechaza<KeyNotFoundException>(repo, () => servicio.AsignarAsync(Pedido(origen: Colonia, destino: Ombues, tramos: [T3]))), "S2b: sin itinerario entre origen y destino → KeyNotFoundException sin cambios");
    Verificar(repo.Asignaciones.Count == 0 && repo.Abonos.Count == 0 && repo.Escrituras == 0, "S2b: ningún rechazo escribió en el repositorio");

    // El mes en curso se acepta (cubre del 1 al último día) y cualquiera futuro también.
    var enCurso = await servicio.AsignarAsync(Pedido(mes: "2026-11", tramos: [T3]));
    Verificar(enCurso.VigenteDesde == new DateOnly(2026, 11, 1) && enCurso.VigenteHasta == new DateOnly(2026, 11, 30), "S2b: el mes en curso se acepta y cubre del día 1 al último");
    var lejano = await servicio.AsignarAsync(Pedido(mes: "2027-02", tramos: [T3]));
    Verificar(lejano.VigenteDesde == new DateOnly(2027, 2, 1) && lejano.VigenteHasta == new DateOnly(2027, 2, 28), "S2b: un mes futuro se acepta (febrero termina el 28)");
    var bisiesto = await servicio.AsignarAsync(Pedido(mes: "2028-02", tramos: [T3]));
    Verificar(bisiesto.VigenteHasta == new DateOnly(2028, 2, 29), "S2b: el último día respeta los años bisiestos");

    // Mes calendario en hora de Uruguay: 2026-12-01 02:30 UTC todavía es 30 de noviembre allá.
    var antesDeMedianoche = NuevoServicio(NuevoRepo(), new RelojPrueba(new DateTime(2026, 12, 1, 2, 30, 0, DateTimeKind.Utc)));
    Verificar(await Capturar(() => antesDeMedianoche.AsignarAsync(Pedido(mes: "2026-11", tramos: [T3]))) is null,
        "S2b: a las 23:30 del 30/11 en Uruguay noviembre sigue siendo el mes en curso aunque UTC ya sea diciembre");
    var despues = NuevoServicio(NuevoRepo(), new RelojPrueba(new DateTime(2026, 12, 1, 3, 30, 0, DateTimeKind.Utc)));
    Verificar(await Capturar(() => despues.AsignarAsync(Pedido(mes: "2026-11", tramos: [T3]))) is ArgumentException,
        "S2b: pasada la medianoche de Uruguay noviembre ya es un mes pasado");
});

// ---------- duplicados: mismo pasajero + mismo itinerario + mismo mes ----------
await Caso("duplicados", async () =>
{
    var repo = NuevoRepo();
    var servicio = NuevoServicio(repo, new RelojPrueba(ahora));
    await servicio.AsignarAsync(Pedido(mes: "2026-12"));
    Verificar(await Rechaza<AbonoConflictoException>(repo, () => servicio.AsignarAsync(Pedido(mes: "2026-12", unidades: 30))),
        "L5: el mismo pasajero, itinerario y mes → AbonoConflictoException (409) sin cambios");
    var directo = await servicio.AsignarAsync(Pedido(mes: "2026-12", tramos: [T3]));
    Verificar(directo.Abonos.Count == 1 && repo.Asignaciones.Count == 2, "L5: otro itinerario en el mismo mes se permite");
    var otroMes = await servicio.AsignarAsync(Pedido(mes: "2027-01"));
    Verificar(otroMes.Mes == "2027-01" && repo.Asignaciones.Count == 3, "L5: el mismo itinerario en otro mes se permite");
    var otroPasajero = await servicio.AsignarAsync(Pedido(correo: CorreoPasajero2, mes: "2026-12"));
    Verificar(otroPasajero.CorreoPasajero == CorreoPasajero2 && repo.Asignaciones.Count == 4, "L5: otro pasajero con el mismo itinerario y mes se permite");

    // Tras renovar sigue habiendo un conjunto vigente: asignar de nuevo sigue siendo un duplicado.
    var original = repo.Asignaciones.First(a => a.PasajeroId == "US-1" && a.Generacion == 1 && a.ClaveItinerario.Contains(Radial) && a.VigenteDesde.Month == 12);
    await servicio.RenovarAsync(original.Id, Renov(10));
    Verificar(await Rechaza<AbonoConflictoException>(repo, () => servicio.AsignarAsync(Pedido(mes: "2026-12"))),
        "L5: después de renovar, asignar el mismo itinerario y mes sigue siendo duplicado (se usa Renovar)");

    // Carrera: dos asignaciones iguales a la vez; la clave única deja pasar solo una.
    var carrera = NuevoRepo();
    carrera.ExigirLlegadaSimultanea = true;
    var s = NuevoServicio(carrera, new RelojPrueba(ahora));
    var resultados = await Task.WhenAll(Capturar(() => s.AsignarAsync(Pedido())), Capturar(() => s.AsignarAsync(Pedido())));
    Verificar(resultados.Count(r => r is null) == 1 && resultados.Count(r => r is AbonoConflictoException) == 1
        && carrera.Asignaciones.Count == 1 && carrera.Abonos.Count == 2,
        "L5: dos asignaciones simultáneas iguales → una se guarda y la otra es conflicto, sin abonos huérfanos");
});

// ---------- renovación: conjunto nuevo que reemplaza al vigente ----------
await Caso("renovar", async () =>
{
    var repo = NuevoRepo();
    var servicio = NuevoServicio(repo, new RelojPrueba(ahora));
    var original = await servicio.AsignarAsync(Pedido(unidades: 20));
    repo.Abonos.Single(a => a.Orden == 1).Saldo = 3; // sobrante que se pierde (L5)
    var qrViejos = repo.Abonos.Select(a => a.QrOpaco).ToList();

    var nuevo = await servicio.RenovarAsync(original.Id, Renov(10));
    Verificar(nuevo.Id != original.Id && nuevo.Generacion == 2 && nuevo.Mes == "2026-12" && nuevo.Abonos.Count == 2
        && nuevo.Abonos.All(a => a.Iniciales == 10 && a.Saldo == 10), "L3: renovar crea un conjunto nuevo del mismo itinerario y mes con saldo completo; el sobrante no se arrastra");
    var viejo = repo.Asignaciones.Single(a => a.Id == original.Id);
    Verificar(viejo.ReemplazadaUtc == ahora && repo.Asignaciones.Count(a => a.ReemplazadaUtc is null) == 1,
        "L3: el conjunto anterior queda marcado como reemplazado y solo hay uno vigente");
    Verificar(repo.Abonos.Count == 4 && repo.Abonos.Where(a => a.AsignacionId == original.Id).All(a => qrViejos.Contains(a.QrOpaco))
        && repo.Abonos.Where(a => a.AsignacionId == nuevo.Id).All(a => !qrViejos.Contains(a.QrOpaco)),
        "L3: los abonos nuevos traen QR nuevos; los del conjunto reemplazado se conservan sin uso (historial)");
    var propios = await servicio.ListarPropiosAsync(Publico1);
    Verificar(propios.Conjuntos.Count == 1 && propios.Conjuntos[0].AsignacionId == nuevo.Id
        && !propios.Conjuntos[0].Abonos.Any(a => qrViejos.Contains(a.QrOpaco ?? "")),
        "L5: el pasajero solo ve el conjunto nuevo; los QR del reemplazado desaparecen");
    var admin = await servicio.ListarDePasajeroAsync(CorreoPasajero1);
    Verificar(admin.Count == 1 && admin[0].Id == nuevo.Id, "L5: el administrador solo lista el conjunto vigente");

    // Rechazos sin cambios.
    Verificar(await Rechaza<AbonoConflictoException>(repo, () => servicio.RenovarAsync(original.Id, Renov(5))),
        "L3: renovar un conjunto ya reemplazado → AbonoConflictoException (409) sin cambios");
    Verificar(await Rechaza<KeyNotFoundException>(repo, () => servicio.RenovarAsync("no-existe", Renov(5))),
        "L3: renovar un conjunto inexistente → KeyNotFoundException (404) sin cambios");
    Verificar(await Rechaza<ArgumentException>(repo, () => servicio.RenovarAsync(nuevo.Id, Renov(0))),
        "L6: renovar con 0 unidades → ArgumentException sin cambios");
    Verificar(await Rechaza<ArgumentException>(repo, () => servicio.RenovarAsync(nuevo.Id, Renov(61))),
        "L6: renovar con 61 unidades → ArgumentException sin cambios");

    // L9: un conjunto de un mes ya terminado se renueva hacia el mes en curso o uno futuro; el mes viejo no se acepta.
    var enNoviembre = await servicio.AsignarAsync(Pedido(mes: "2026-11", tramos: [T3]));
    var enDiciembre = NuevoServicio(repo, new RelojPrueba(new DateTime(2026, 12, 2, 15, 0, 0, DateTimeKind.Utc)));
    Verificar(await Rechaza<ArgumentException>(repo, () => enDiciembre.RenovarAsync(enNoviembre.Id, Renov(10, "2026-11"))),
        "L9: renovar hacia un mes pasado → ArgumentException (400) sin cambios");
    var deNoviembreADiciembre = await enDiciembre.RenovarAsync(enNoviembre.Id, Renov(10, "2026-12"));
    Verificar(deNoviembreADiciembre.Mes == "2026-12" && deNoviembreADiciembre.Generacion == 2 && deNoviembreADiciembre.Abonos.Count == 1
        && deNoviembreADiciembre.Abonos[0].Iniciales == 10 && repo.Asignaciones.Single(a => a.Id == enNoviembre.Id).ReemplazadaUtc is not null,
        "L9: un conjunto de un mes terminado se renueva hacia el mes en curso y deja de usarse");

    // L12/F-A: renovar hacia un mes sin servicios para ese itinerario se bloquea igual que asignar (404, mismo mensaje).
    // Mismas paradas y tramos, pero sin servicios en el mes elegido (solo hubo en 2026-01).
    var enero2026 = (new DateTime(2026, 1, 1), new DateTime(2026, 1, 31));
    var sinServicios = NuevoServicio(repo, new RelojPrueba(ahora), new FakeBusquedaItinerarios(
        [(Ombues, "Ombúes"), (Radial, "Radial de Conchillas"), (Colonia, "Colonia"), (Lejana, "Sin servicio")],
        [(T1, Ombues, Radial), (T2, Radial, Colonia), (T3, Ombues, Colonia)],
        [(T1, new TimeSpan(8, 0, 0), TimeSpan.FromMinutes(30)), (T2, new TimeSpan(8, 45, 0), TimeSpan.FromMinutes(75)), (T3, new TimeSpan(9, 0, 0), TimeSpan.FromHours(2))],
        new Dictionary<string, (DateTime, DateTime)> { [T1] = enero2026, [T2] = enero2026, [T3] = enero2026 }));
    var antesSinServicios = repo.Estado();
    var errorSinServicios = await Capturar(() => sinServicios.RenovarAsync(nuevo.Id, Renov(7)));
    var errorAsignar = await Capturar(() => sinServicios.AsignarAsync(Pedido(unidades: 7)));
    Verificar(errorSinServicios is KeyNotFoundException && errorAsignar is KeyNotFoundException && errorSinServicios.Message == errorAsignar.Message
        && errorSinServicios.Message == "No hay itinerarios entre las paradas indicadas en ese mes." && repo.Estado() == antesSinServicios,
        "L12/F-A: renovar hacia un mes sin servicios → KeyNotFoundException con el mismo mensaje que asignar, sin cambios (el conjunto sigue vigente, no hay conjunto nuevo)");
    Verificar(repo.Asignaciones.Single(a => a.Id == nuevo.Id).ReemplazadaUtc is null && repo.Asignaciones.Count(a => a.ReemplazadaUtc is null) == 2,
        "L12/F-A: tras el rechazo el conjunto actual sigue activo y no se creó otro");
    // Hay servicios del mes pero ya no ofrecen este itinerario: tampoco se renueva (debe seguir siendo una opción del mes).
    var soloDirecto = NuevoServicio(repo, new RelojPrueba(ahora), new FakeBusquedaItinerarios(
        [(Ombues, "Ombúes"), (Radial, "Radial de Conchillas"), (Colonia, "Colonia")], [(T3, Ombues, Colonia)], [(T3, new TimeSpan(9, 0, 0), TimeSpan.FromHours(2))]));
    Verificar(await Rechaza<ArgumentException>(repo, () => soloDirecto.RenovarAsync(nuevo.Id, Renov(7))),
        "L12/F-A: renovar un itinerario que ese mes ya no es una opción → ArgumentException (400) sin cambios, como al asignar");
    var otra = await NuevoServicio(repo, new RelojPrueba(ahora)).RenovarAsync(nuevo.Id, Renov(7));
    Verificar(otra.Generacion == 3 && otra.Abonos.Select(a => a.Origen.Id).SequenceEqual([Ombues, Radial]), "L3: renovar reutiliza los pares de paradas del conjunto reemplazado cuando el mes los ofrece");

    // Dos renovaciones simultáneas: solo una reemplaza.
    var carrera = NuevoRepo();
    var s = NuevoServicio(carrera, new RelojPrueba(ahora));
    var base1 = await s.AsignarAsync(Pedido());
    carrera.ExigirLlegadaSimultanea = true;
    var resultados = await Task.WhenAll(Capturar(() => s.RenovarAsync(base1.Id, Renov(9))),
        Capturar(() => s.RenovarAsync(base1.Id, Renov(8))));
    Verificar(resultados.Count(r => r is null) == 1 && resultados.Count(r => r is AbonoConflictoException) == 1
        && carrera.Asignaciones.Count == 2 && carrera.Asignaciones.Count(a => a.ReemplazadaUtc is null) == 1 && carrera.Abonos.Count == 4,
        "L3: dos renovaciones simultáneas → una gana y la otra es conflicto; queda un único conjunto vigente");
});

// ---------- suspender y reactivar el conjunto entero ----------
await Caso("suspension", async () =>
{
    var repo = NuevoRepo();
    var servicio = NuevoServicio(repo, new RelojPrueba(ahora));
    var conjunto = await servicio.AsignarAsync(Pedido(mes: "2026-11"));
    var otroPasajero = await servicio.AsignarAsync(Pedido(correo: CorreoPasajero2, mes: "2026-11"));

    var suspendido = await servicio.SuspenderAsync(conjunto.Id);
    Verificar(suspendido.Suspendida && suspendido.Abonos.All(a => a.Estado == EstadoAbono.Suspendido),
        "L5: suspender deja todos los abonos del conjunto en Suspendido");
    Verificar(repo.Asignaciones.Single(a => a.Id == conjunto.Id).Suspendida && !repo.Asignaciones.Single(a => a.Id == otroPasajero.Id).Suspendida,
        "L5: la suspensión vive en el conjunto y no toca los de otros pasajeros");
    var vistaPasajero = (await servicio.ListarPropiosAsync(Publico1)).Conjuntos.Single();
    Verificar(vistaPasajero.Suspendido && vistaPasajero.Abonos.All(a => a.Estado == EstadoAbono.Suspendido && a.QrOpaco is null
        && a.MotivoQrOculto == "El abono está suspendido por la administración."),
        "L5: el pasajero ve ambos abonos suspendidos, sin QR y con el motivo");

    var reactivado = await servicio.ReactivarAsync(conjunto.Id);
    Verificar(!reactivado.Suspendida && reactivado.Abonos.All(a => a.Estado == EstadoAbono.Activo), "L5: reactivar devuelve todo el conjunto a Activo");
    var vistaActiva = (await servicio.ListarPropiosAsync(Publico1)).Conjuntos.Single();
    Verificar(vistaActiva.Abonos.All(a => a.QrOpaco is { Length: 64 } && a.MotivoQrOculto is null), "L5: reactivado, el QR vuelve a mostrarse");

    var escrituras = repo.Escrituras;
    await servicio.ReactivarAsync(conjunto.Id);
    Verificar(repo.Escrituras == escrituras, "L5: reactivar un conjunto ya activo no escribe (idempotente)");

    Verificar(await Rechaza<KeyNotFoundException>(repo, () => servicio.SuspenderAsync("no-existe")), "L5: suspender un conjunto inexistente → KeyNotFoundException sin cambios");
    Verificar(await Rechaza<KeyNotFoundException>(repo, () => servicio.ReactivarAsync("no-existe")), "L5: reactivar un conjunto inexistente → KeyNotFoundException sin cambios");
    var renovado = await servicio.RenovarAsync(conjunto.Id, Renov(4));
    Verificar(await Rechaza<AbonoConflictoException>(repo, () => servicio.SuspenderAsync(conjunto.Id)), "L5: suspender un conjunto reemplazado → AbonoConflictoException sin cambios");
    Verificar(await Rechaza<AbonoConflictoException>(repo, () => servicio.ReactivarAsync(conjunto.Id)), "L5: reactivar un conjunto reemplazado → AbonoConflictoException sin cambios");
    Verificar(!renovado.Suspendida, "L5: un conjunto renovado nace sin suspensión");
});

// ---------- L9: renovar eligiendo el mes ----------
await Caso("renovar-mes", async () =>
{
    var repo = NuevoRepo();
    var servicio = NuevoServicio(repo, new RelojPrueba(ahora));
    var dic = await servicio.AsignarAsync(Pedido(mes: "2026-12", unidades: 20));
    repo.Abonos.Single(a => a.AsignacionId == dic.Id && a.Orden == 1).Saldo = 4; // sobrante que se pierde
    var qrViejos = repo.Abonos.Select(a => a.QrOpaco).ToList();

    var ene = await servicio.RenovarAsync(dic.Id, Renov(15, "2027-01"));
    Verificar(ene.Mes == "2027-01" && ene.VigenteDesde == new DateOnly(2027, 1, 1) && ene.VigenteHasta == new DateOnly(2027, 1, 31) && ene.Generacion == 2
        && ene.Origen.Id == Ombues && ene.Destino.Id == Colonia && ene.Abonos.Select(a => (a.Origen.Id, a.Destino.Id)).SequenceEqual([(Ombues, Radial), (Radial, Colonia)])
        && ene.Abonos.All(a => a.Iniciales == 15 && a.Saldo == 15),
        "L9: renovar con otro mes crea el conjunto del mes elegido, mismo itinerario, unidades nuevas y saldo completo");
    var viejo = repo.Asignaciones.Single(a => a.Id == dic.Id);
    Verificar(viejo.ReemplazadaUtc == ahora && viejo.Vigente is null && repo.Asignaciones.Count(a => a.Vigente == true) == 1,
        "L9: el conjunto anterior deja de usarse (reemplazado, sin saldo arrastrado) y queda uno solo vigente");
    var propios = await servicio.ListarPropiosAsync(Publico1);
    Verificar(propios.Conjuntos.Single().AsignacionId == ene.Id && !propios.Conjuntos.Single().Abonos.Any(a => qrViejos.Contains(a.QrOpaco ?? "")),
        "L9: el pasajero solo ve el conjunto nuevo");

    var feb = await servicio.AsignarAsync(Pedido(mes: "2027-02"));
    Verificar(await Rechaza<AbonoConflictoException>(repo, () => servicio.RenovarAsync(ene.Id, Renov(5, "2027-02"))),
        "L9: renovar hacia un mes donde ese itinerario ya tiene conjunto → AbonoConflictoException (409) sin cambios");
    await servicio.AsignarAsync(Pedido(mes: "2027-03", tramos: [T3]));
    var mar = await servicio.RenovarAsync(ene.Id, Renov(5, "2027-03"));
    Verificar(mar.Mes == "2027-03" && mar.Abonos.Count == 2, "L9: otro itinerario en el mes elegido no impide renovar");
    Verificar(await Rechaza<ArgumentException>(repo, () => servicio.RenovarAsync(mar.Id, Renov(5, "2026-10"))), "L9: renovar hacia un mes pasado → ArgumentException sin cambios");
    Verificar(await Rechaza<ArgumentException>(repo, () => servicio.RenovarAsync(mar.Id, Renov(5, ""))), "L9: renovar sin mes → ArgumentException sin cambios");
    Verificar(await Rechaza<ArgumentException>(repo, () => servicio.RenovarAsync(mar.Id, Renov(5, "marzo"))), "L9: renovar con mes mal formado → ArgumentException sin cambios");
    Verificar(await Rechaza<ArgumentException>(repo, () => servicio.RenovarAsync(mar.Id, Renov(61, "2027-04"))), "L9: renovar con 61 unidades → ArgumentException sin cambios");
    Verificar(feb.Id != mar.Id, "L9: el conjunto de febrero no se tocó");

    // Garantía en la base: dos renovaciones simultáneas de conjuntos distintos hacia el mismo mes (ninguna ve a la otra
    // en el chequeo previo) → una gana y la otra es conflicto; nunca dos vigentes del mismo itinerario y mes.
    var carrera = NuevoRepo();
    var s = NuevoServicio(carrera, new RelojPrueba(ahora));
    var a1 = await s.AsignarAsync(Pedido(mes: "2026-12"));
    var a2 = await s.AsignarAsync(Pedido(mes: "2027-01"));
    carrera.ExigirLlegadaSimultanea = true;
    var resultados = await Task.WhenAll(Capturar(() => s.RenovarAsync(a1.Id, Renov(9, "2027-05"))), Capturar(() => s.RenovarAsync(a2.Id, Renov(8, "2027-05"))));
    Verificar(resultados.Count(r => r is null) == 1 && resultados.Count(r => r is AbonoConflictoException) == 1
        && carrera.Asignaciones.Count(a => a.Vigente == true && a.VigenteDesde == new DateTime(2027, 5, 1)) == 1
        && carrera.Asignaciones.Count(a => a.Vigente == true) == 2 && carrera.Abonos.Count == 6,
        "L9: dos renovaciones simultáneas hacia el mismo mes → una gana y la otra es conflicto, sin abonos huérfanos ni reemplazos a medias");

    // Una asignación y una renovación hacia el mismo itinerario y mes, a la vez.
    var mixta = NuevoRepo();
    var m = NuevoServicio(mixta, new RelojPrueba(ahora));
    var origen = await m.AsignarAsync(Pedido(mes: "2026-12"));
    mixta.ExigirLlegadaSimultanea = true;
    var mezcla = await Task.WhenAll(Capturar(() => m.AsignarAsync(Pedido(mes: "2027-06"))), Capturar(() => m.RenovarAsync(origen.Id, Renov(3, "2027-06"))));
    Verificar(mezcla.Count(r => r is null) == 1 && mezcla.Count(r => r is AbonoConflictoException) == 1
        && mixta.Asignaciones.Count(a => a.Vigente == true && a.VigenteDesde == new DateTime(2027, 6, 1)) == 1,
        "L9: asignar y renovar a la vez hacia el mismo itinerario y mes → una sola queda vigente en ese mes y la otra es conflicto");
});

// ---------- L9: renovar un conjunto suspendido ----------
await Caso("renovar-suspendido", async () =>
{
    var repo = NuevoRepo();
    var servicio = NuevoServicio(repo, new RelojPrueba(ahora));
    var conjunto = await servicio.AsignarAsync(Pedido(mes: "2026-12"));
    await servicio.SuspenderAsync(conjunto.Id);
    var antes = repo.Estado();
    var error = await Capturar(() => servicio.RenovarAsync(conjunto.Id, Renov(10, "2027-01")));
    Verificar(error is AbonoConflictoException && error.Message.Contains("reactivar") && repo.Estado() == antes,
        "L9: renovar un conjunto suspendido → AbonoConflictoException que pide reactivar primero, sin cambios");
    await servicio.ReactivarAsync(conjunto.Id);
    var renovado = await servicio.RenovarAsync(conjunto.Id, Renov(10, "2027-01"));
    Verificar(!renovado.Suspendida && renovado.Abonos.All(a => a.Estado == EstadoAbono.Activo), "L9: reactivado, el conjunto se renueva y el nuevo nace activo");
});

// ---------- L9/F6: el sentido del itinerario no lo cambia ----------
await Caso("sentido", async () =>
{
    var repo = NuevoRepo();
    var servicio = NuevoServicio(repo, new RelojPrueba(ahora), BusquedaConReversos());
    var ida = await servicio.AsignarAsync(Pedido(mes: "2026-12"));
    Verificar(await Rechaza<AbonoConflictoException>(repo, () => servicio.AsignarAsync(Pedido(origen: Colonia, destino: Ombues, tramos: [R2, R1], mes: "2026-12"))),
        "L9: el itinerario de vuelta (mismos tramos al revés) es el mismo itinerario → AbonoConflictoException sin cambios");
    var vuelta = await servicio.AsignarAsync(Pedido(origen: Colonia, destino: Ombues, tramos: [R2, R1], mes: "2027-01"));
    Verificar(repo.Asignaciones.Select(a => a.ClaveItinerario).Distinct().Count() == 1 && vuelta.Abonos.Count == 2,
        "L9: ida y vuelta comparten la misma identidad de itinerario guardada; en otro mes se permite");
    var directo = await servicio.AsignarAsync(Pedido(tramos: [T3], mes: "2026-12"));
    Verificar(await Rechaza<AbonoConflictoException>(repo, () => servicio.AsignarAsync(Pedido(origen: Colonia, destino: Ombues, tramos: [R3], mes: "2026-12"))),
        "L9: el directo de vuelta también es el mismo itinerario");
    Verificar(directo.Abonos.Count == 1, "L9: la ida directa, distinta del itinerario con transbordo, se permite");
    // Renovar hacia un mes donde ya existe el sentido contrario también es duplicado.
    Verificar(await Rechaza<AbonoConflictoException>(repo, () => servicio.RenovarAsync(vuelta.Id, Renov(5, "2026-12"))),
        "L9: renovar la vuelta hacia un mes donde ya está la ida → AbonoConflictoException sin cambios");
    Verificar(ida.Mes == "2026-12", "L9: la ida original sigue vigente");
});

// ---------- L9/F3: opciones de itinerario según los servicios del mes elegido ----------
await Caso("opciones-mes", async () =>
{
    var ventanas = new Dictionary<string, (DateTime, DateTime)>
    {
        [T1] = (new DateTime(2026, 12, 1), new DateTime(2027, 1, 31)),
        [T2] = (new DateTime(2026, 12, 1), new DateTime(2027, 1, 31)),
        [T3] = (new DateTime(2027, 1, 1), new DateTime(2027, 1, 31))
    };
    FakeBusquedaItinerarios Busqueda() => new(
        paradas: [(Ombues, "Ombúes"), (Radial, "Radial de Conchillas"), (Colonia, "Colonia"), (Lejana, "Sin servicio")],
        tramos: [(T1, Ombues, Radial), (T2, Radial, Colonia), (T3, Ombues, Colonia)],
        plantillas: [(T1, new TimeSpan(8, 0, 0), TimeSpan.FromMinutes(30)), (T2, new TimeSpan(8, 45, 0), TimeSpan.FromMinutes(75)), (T3, new TimeSpan(9, 0, 0), TimeSpan.FromHours(2))],
        ventanas: ventanas);
    var busqueda = Busqueda();
    var servicio = NuevoServicio(NuevoRepo(), new RelojPrueba(ahora), busqueda);
    var diciembre = await servicio.ListarOpcionesAsync(Ombues, Colonia, "2026-12");
    Verificar(diciembre.Count == 1 && diciembre[0].Tramos.Select(t => t.TramoId).SequenceEqual([T1, T2]), "L9: en diciembre solo hay el itinerario con transbordo");
    Verificar(busqueda.ConsultasDeServicios == 1 && busqueda.ConsultasDeTarifas == 1,
        "L9: las opciones del mes salen de una sola consulta de servicios y una de tarifas, no de una búsqueda por día");
    var enero = await servicio.ListarOpcionesAsync(Ombues, Colonia, "2027-01");
    Verificar(enero.Count == 2 && enero[0].Tramos.Select(t => t.TramoId).SequenceEqual([T3]), "L9: en enero (más allá de los próximos 14 días) aparece también el directo");
    var sinServicios = await Capturar(() => servicio.ListarOpcionesAsync(Ombues, Colonia, "2027-02"));
    Verificar(sinServicios is KeyNotFoundException && sinServicios.Message == "No hay itinerarios entre las paradas indicadas en ese mes.",
        "L9: un mes sin servicios para esa ruta → KeyNotFoundException (404) con un mensaje claro");
    Verificar(await Capturar(() => servicio.ListarOpcionesAsync(Ombues, Colonia, null)) is ArgumentException, "L9: opciones sin mes → ArgumentException (400)");
    Verificar(await Capturar(() => servicio.ListarOpcionesAsync(Ombues, Colonia, "enero")) is ArgumentException, "L9: opciones con mes mal formado → ArgumentException (400)");
    Verificar(await Capturar(() => servicio.ListarOpcionesAsync(Ombues, Colonia, "2026-10")) is ArgumentException, "L9: opciones de un mes pasado → ArgumentException (400)");

    var repo = NuevoRepo();
    var asignador = NuevoServicio(repo, new RelojPrueba(ahora), Busqueda());
    Verificar(await Rechaza<ArgumentException>(repo, () => asignador.AsignarAsync(Pedido(tramos: [T3], mes: "2026-12"))),
        "L9: asignar un itinerario sin servicios ese mes → ArgumentException sin cambios");
    var enEnero = await asignador.AsignarAsync(Pedido(tramos: [T3], mes: "2027-01", unidades: 4));
    Verificar(enEnero.Abonos.Count == 1 && enEnero.Mes == "2027-01", "L9: asignar el directo en enero, donde sí tiene servicios");
});

// ---------- MVP-006 L22: el escenario demo del reinicio local tiene servicios hasta el 2026-12-31 ----------
await Caso("escenario-demo-diciembre", async () =>
{
    var semilla = new DateTime(2026, 12, 1);
    var fin = new DateOnly(2026, 12, 31);
    var escenario = API_Berruti.Data.EscenarioOperativoDemo.ConstruirRango(semilla, fin);
    var dias = escenario.Servicios.Select(s => s.Salida.Date).Distinct().Order().ToList();
    Verificar(dias.Count == 31 && dias[0] == semilla && dias[^1] == new DateTime(2026, 12, 31) && escenario.Servicios.Count == 62,
        "L22: el escenario demo genera los 2 servicios de cada día del 2026-12-01 al 2026-12-31 (62)");
    Verificar(escenario.Servicios.All(s => DateOnly.FromDateTime(s.Salida) <= fin && DateOnly.FromDateTime(s.Llegada) <= fin),
        "L22: ningún servicio demo sale ni llega después del 2026-12-31");
    Verificar(escenario.Paradas.Count == 3 && escenario.Tramos.Count == 2 && escenario.Tarifas.Count == 2 &&
        escenario.Servicios.All(s => escenario.Tramos.Any(t => t.Id == s.TramoId)),
        "L22: las paradas, los tramos y las tarifas se siembran una sola vez y todos los servicios los referencian");
    Verificar(escenario.Servicios.Select(s => s.Id).Distinct().Count() == 62 && escenario.Salidas.Select(s => s.Id).Distinct().Count() == 31 &&
        escenario.Salidas.Select(s => s.Id).Order().SequenceEqual(Enumerable.Range(1, 31).Select(n => $"SA-{n}").Order()),
        "L22: cada día tiene su salida SA-n única y los servicios con salida la referencian");
    var conSalida = escenario.Servicios.Where(s => s.SalidaId is not null).ToList();
    Verificar(conSalida.Count == 31 && conSalida.All(s => escenario.Salidas.Single(x => x.Id == s.SalidaId).Fecha == DateOnly.FromDateTime(s.Salida)) &&
        escenario.AsientosSalida.Count == 31 * 46 && escenario.ParadasSalida.Count == 31 * 2 &&
        escenario.AsientosSalida.GroupBy(a => a.SalidaId).All(g => g.Count() == 46),
        "L22: 46 asientos y 2 paradas por salida, y cada servicio con salida la tiene el mismo día");
    Verificar(escenario.Tarifas.All(t => t.VigenteDesde <= semilla && t.VigenteHasta >= fin.ToDateTime(TimeOnly.MinValue)),
        "L22: las tarifas rigen durante todo el rango sembrado");
    // Una semilla posterior al fin no recorta el comportamiento de un solo día.
    var unico = API_Berruti.Data.EscenarioOperativoDemo.ConstruirRango(new DateTime(2027, 2, 3), fin);
    Verificar(unico.Servicios.Count == 2 && unico.Salidas.Count == 1, "L22: una semilla posterior al 2026-12-31 siembra solo ese día, como antes");

    var busqueda = new EscenarioBusqueda(escenario);
    var servicio = new AbonosService(NuevoRepo(), new ItinerariosService(busqueda, new RelojPrueba(ahora), parametros), new RelojPrueba(ahora), parametros);
    var diciembre = await servicio.ListarOpcionesAsync(escenario.Paradas[0].Id, escenario.Paradas[2].Id, "2026-12");
    Verificar(diciembre.Count == 1 && diciembre[0].Tramos.Count == 2, "L22: con el escenario demo hay una opción Ombúes→Colonia (un transbordo) para 2026-12");
    var enero = await Capturar(() => servicio.ListarOpcionesAsync(escenario.Paradas[0].Id, escenario.Paradas[2].Id, "2027-01"));
    Verificar(enero is KeyNotFoundException, "L22: no hay opciones para 2027-01 (L12 sigue vigente: mes sin servicios → 404)");
});

// ---------- F4b: suspender / reactivar con el conjunto reemplazado entre la lectura y la escritura ----------
await Caso("suspension-concurrente", async () =>
{
    var repo = NuevoRepo();
    var servicio = NuevoServicio(repo, new RelojPrueba(ahora));
    var conjunto = await servicio.AsignarAsync(Pedido(mes: "2026-12"));
    repo.AntesDeSuspender = () => repo.Asignaciones.Single(a => a.Id == conjunto.Id).ReemplazadaUtc = ahora;
    var error = await Capturar(() => servicio.SuspenderAsync(conjunto.Id));
    Verificar(error is AbonoConflictoException && !repo.Asignaciones.Single(a => a.Id == conjunto.Id).Suspendida,
        "F4b: suspender un conjunto reemplazado a mitad de la operación → AbonoConflictoException, sin devolver una suspensión falsa");

    var otro = NuevoRepo();
    var s2 = NuevoServicio(otro, new RelojPrueba(ahora));
    var c2 = await s2.AsignarAsync(Pedido(mes: "2026-12"));
    await s2.SuspenderAsync(c2.Id);
    otro.AntesDeSuspender = () => otro.Asignaciones.Single(a => a.Id == c2.Id).ReemplazadaUtc = ahora;
    Verificar(await Capturar(() => s2.ReactivarAsync(c2.Id)) is AbonoConflictoException, "F4b: reactivar un conjunto reemplazado a mitad de la operación → AbonoConflictoException");
});

// ---------- F-C: bloqueo o interbloqueo de MySQL → mismo conflicto que una escritura simultánea ----------
await Caso("bloqueo-mysql", async () =>
{
    var bloqueo = new AbonosEscrituraConcurrenteException(new Exception("1205"));
    var repo = NuevoRepo();
    var servicio = NuevoServicio(repo, new RelojPrueba(ahora));
    var conjunto = await servicio.AsignarAsync(Pedido());
    repo.FalloAlReemplazar = bloqueo;
    var errorRenovar = await Capturar(() => servicio.RenovarAsync(conjunto.Id, Renov(5)));
    Verificar(errorRenovar is AbonoConflictoException && errorRenovar.Message.Contains("Reintent"),
        "F-C: un bloqueo de MySQL al renovar → AbonoConflictoException con mensaje de reintento");
    repo.FalloAlReemplazar = new InvalidOperationException("otro error");
    Verificar(await Capturar(() => servicio.RenovarAsync(conjunto.Id, Renov(5))) is InvalidOperationException, "F-C: cualquier otra excepción al renovar se relanza");
    repo.FalloAlReemplazar = null;
    repo.FalloAlSuspender = bloqueo;
    var errorSuspender = await Capturar(() => servicio.SuspenderAsync(conjunto.Id));
    Verificar(errorSuspender is AbonoConflictoException && errorSuspender.Message.Contains("Reintent") && !repo.Asignaciones.Single(a => a.Id == conjunto.Id).Suspendida,
        "F-C: un bloqueo de MySQL al suspender → AbonoConflictoException con mensaje de reintento, sin suspender");
    repo.FalloAlSuspender = new InvalidOperationException("otro error");
    Verificar(await Capturar(() => servicio.SuspenderAsync(conjunto.Id)) is InvalidOperationException, "F-C: cualquier otra excepción al suspender se relanza");

    Verificar(AbonosEscrituraConcurrenteException.EsBloqueoOInterbloqueo(ErrorMySql("Lock wait timeout exceeded", 1205))
        && AbonosEscrituraConcurrenteException.EsBloqueoOInterbloqueo(new DbUpdateException("x", ErrorMySql("Deadlock found", 1213)))
        && !AbonosEscrituraConcurrenteException.EsBloqueoOInterbloqueo(ErrorMySql("Duplicate entry", 1062))
        && !AbonosEscrituraConcurrenteException.EsBloqueoOInterbloqueo(new InvalidOperationException("x")),
        "F-C: el repositorio reconoce 1205 y 1213 (también dentro de DbUpdateException) y no otros códigos de MySQL");
});

// ---------- F7: mes de siembra en hora de Uruguay ----------
await Caso("siembra", () =>
{
    Verificar(FabricaAbonos.PrimerDiaDelMes(new DateTime(2026, 12, 1, 2, 30, 0, DateTimeKind.Utc), zona) == new DateTime(2026, 11, 1),
        "F7: a las 23:30 del 30/11 en Uruguay el mes de siembra sigue siendo noviembre aunque UTC ya sea diciembre");
    Verificar(FabricaAbonos.PrimerDiaDelMes(new DateTime(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc), zona) == new DateTime(2026, 12, 1),
        "F7: pasada la medianoche de Uruguay el mes de siembra es diciembre");
    Verificar(FabricaAbonos.PrimerDiaDelMes(ahora, zona) == new DateTime(2026, 11, 1), "F7: a mitad de mes el mes de siembra es el mes en curso");
    return Task.CompletedTask;
});

// ---------- S3: consulta del pasajero ----------
await Caso("S3", async () =>
{
    var repo = NuevoRepo();
    var reloj = new RelojPrueba(ahora);
    var servicio = NuevoServicio(repo, reloj);
    var noviembre = await servicio.AsignarAsync(Pedido(mes: "2026-11"));
    var diciembre = await servicio.AsignarAsync(Pedido(mes: "2026-12", tramos: [T3], unidades: 8));
    var ajeno = await servicio.AsignarAsync(Pedido(correo: CorreoPasajero2, mes: "2026-11", unidades: 15));
    var qrAjenos = repo.Abonos.Where(a => a.AsignacionId == ajeno.Id).Select(a => a.QrOpaco).ToList();

    var lista = await servicio.ListarPropiosAsync(Publico1);
    Verificar(lista.Conjuntos.Select(c => c.AsignacionId).SequenceEqual([diciembre.Id, noviembre.Id]), "S3: los conjuntos propios, el mes más reciente primero");
    var conjuntoNov = lista.Conjuntos[1];
    var primero = conjuntoNov.Abonos[0];
    Verificar(primero.Origen.Nombre == "Ombúes" && primero.Destino.Nombre == "Radial de Conchillas" && primero.VigenteDesde == new DateOnly(2026, 11, 1)
        && primero.VigenteHasta == new DateOnly(2026, 11, 30) && primero.Iniciales == 20 && primero.Saldo == 20 && primero.Estado == EstadoAbono.Activo,
        "S3: cada abono informa su par de paradas, vigencia, iniciales, saldo y estado");
    Verificar(primero.QrOpaco == repo.Abonos.Single(a => a.Id == primero.Id).QrOpaco && primero.MotivoQrOculto is null, "S3: un abono activo y vigente entrega su QR");
    Verificar(!lista.Conjuntos.SelectMany(c => c.Abonos).Any(a => qrAjenos.Contains(a.QrOpaco ?? "")) && repo.UltimoPasajeroConsultado == "US-1",
        "S3: el pasajero solo ve sus abonos (la identidad sale del token, no de la solicitud)");
    Verificar((await servicio.ListarPropiosAsync(Publico2)).Conjuntos.Single().AsignacionId == ajeno.Id, "S3: otro pasajero ve únicamente el suyo");

    // Mes futuro: activo pero todavía no vigente → sin QR y con el motivo.
    var futuro = lista.Conjuntos[0].Abonos.Single();
    Verificar(futuro.Estado == EstadoAbono.Activo && futuro.QrOpaco is null && futuro.MotivoQrOculto == "El abono es válido desde el 2026-12-01.",
        "L5: un abono de un mes futuro no muestra QR hasta su vigencia y dice desde cuándo");

    // Agotado: saldo en 0 (lo deja el descuento atómico de T2b).
    repo.Abonos.Single(a => a.Id == primero.Id).Saldo = 0;
    var agotado = (await servicio.ListarPropiosAsync(Publico1)).Conjuntos.Single(c => c.AsignacionId == noviembre.Id).Abonos[0];
    Verificar(agotado.Estado == EstadoAbono.Agotado && agotado.QrOpaco is null && agotado.MotivoQrOculto == "El abono no tiene saldo."
        && (await servicio.ListarPropiosAsync(Publico1)).Conjuntos.Single(c => c.AsignacionId == noviembre.Id).Abonos[1].Estado == EstadoAbono.Activo,
        "L5: un abono agotado se oculta con su motivo y no afecta al otro abono del conjunto");

    // Vencido: el mes terminó en hora de Uruguay.
    reloj.Definir(new DateTime(2026, 12, 1, 2, 30, 0, DateTimeKind.Utc));
    var finDeMes = (await servicio.ListarPropiosAsync(Publico1)).Conjuntos.Single(c => c.AsignacionId == noviembre.Id).Abonos[1];
    Verificar(finDeMes.Estado == EstadoAbono.Activo && finDeMes.QrOpaco is not null, "S3: el último día del mes (23:30 en Uruguay) sigue activo con QR");
    reloj.Definir(new DateTime(2026, 12, 1, 3, 30, 0, DateTimeKind.Utc));
    var vencidos = (await servicio.ListarPropiosAsync(Publico1)).Conjuntos.Single(c => c.AsignacionId == noviembre.Id).Abonos;
    Verificar(vencidos.All(a => a.Estado == EstadoAbono.Vencido && a.QrOpaco is null && a.MotivoQrOculto == "El abono venció el 2026-11-30."),
        "L5: pasada la medianoche de Uruguay el mes termina: Vencido, sin QR y con el motivo");
    var diciembreActivo = (await servicio.ListarPropiosAsync(Publico1)).Conjuntos.Single(c => c.AsignacionId == diciembre.Id).Abonos.Single();
    Verificar(diciembreActivo.Estado == EstadoAbono.Activo && diciembreActivo.QrOpaco is not null, "S3: llegado diciembre el abono de diciembre ya muestra su QR");

});

await Caso("S3-identidad", async () =>
{
    var repo = NuevoRepo();
    repo.Usuarios.Add(new("US-4", "pasajero-publico-4", "sin-abonos@example.test", "Pasajero"));
    var servicio = NuevoServicio(repo, new RelojPrueba(ahora));
    Verificar((await servicio.ListarPropiosAsync("pasajero-publico-4")).Conjuntos.Count == 0, "S3: un pasajero sin abonos recibe una lista vacía");
    Verificar(await Capturar(() => servicio.ListarPropiosAsync(PublicoCobrador)) is UnauthorizedAccessException, "S3: una cuenta que no es pasajero → UnauthorizedAccessException (401)");
    Verificar(await Capturar(() => servicio.ListarPropiosAsync("desconocido")) is UnauthorizedAccessException, "S3: una identidad desconocida → UnauthorizedAccessException (401)");
    Verificar(await Capturar(() => servicio.ListarPropiosAsync(" ")) is UnauthorizedAccessException, "S3: sin identidad → UnauthorizedAccessException (401)");
});

// ---------- listado por pasajero (administrador) ----------
await Caso("listado-admin", async () =>
{
    var repo = NuevoRepo();
    var servicio = NuevoServicio(repo, new RelojPrueba(ahora));
    Verificar((await servicio.ListarDePasajeroAsync(CorreoPasajero1)).Count == 0, "S6: un pasajero sin abonos → lista vacía");
    var a = await servicio.AsignarAsync(Pedido(mes: "2026-12"));
    var b = await servicio.AsignarAsync(Pedido(mes: "2027-01", tramos: [T3]));
    await servicio.AsignarAsync(Pedido(correo: CorreoPasajero2));
    var lista = await servicio.ListarDePasajeroAsync(CorreoPasajero1);
    Verificar(lista.Select(x => x.Id).SequenceEqual([b.Id, a.Id]) && lista.All(x => x.CorreoPasajero == CorreoPasajero1),
        "S6: el listado trae solo los conjuntos del pasajero pedido, el mes más reciente primero");
    Verificar(await Capturar(() => servicio.ListarDePasajeroAsync("nadie@example.test")) is KeyNotFoundException, "S6: pasajero inexistente → KeyNotFoundException (404)");
    Verificar(await Capturar(() => servicio.ListarDePasajeroAsync(CorreoCobrador)) is KeyNotFoundException, "S6: una cuenta que no es Pasajero → KeyNotFoundException (404)");
    Verificar(await Capturar(() => servicio.ListarDePasajeroAsync("")) is ArgumentException, "S6: sin correo → ArgumentException (400)");
});

// ---------- HTTP real: autorización y contratos JSON ----------
await Caso("http", async () =>
{
    const string clave = "clave-sintetica-solo-pruebas-0123456789-abcdef";
    var configuracion = new Dictionary<string, string?>
    {
        ["Jwt:Key"] = clave, ["Jwt:Issuer"] = "berruti-api-prueba", ["Jwt:Audience"] = "berruti-clientes-prueba",
        ["ConnectionStrings:Berruti"] = "Server=localhost;Database=berrutilocal;User ID=berruti_app;Password=ficticia-no-conexion"
    };
    var repo = NuevoRepo();
    var reloj = new RelojPrueba(ahora);
    var builder = WebApplication.CreateBuilder();
    builder.WebHost.UseUrls("http://127.0.0.1:0");
    builder.Logging.ClearProviders();
    builder.Configuration.AddInMemoryCollection(configuracion);
    builder.Services.AgregarAutenticacionLocal(builder.Configuration, builder.Environment);
    builder.Services.AddSingleton<API_Berruti.Repositories.Authentication.IVersionesCredencialRepository>(new VersionesSinCambios());
    builder.Services.AddControllers().AddApplicationPart(typeof(AbonosController).Assembly)
        .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false)));
    builder.Services.AddSingleton<TimeProvider>(reloj);
    builder.Services.AddSingleton(parametros);
    builder.Services.AddSingleton<IAbonosRepository>(repo);
    builder.Services.AddSingleton<IBusquedaItinerariosRepository>(NuevaBusqueda());
    builder.Services.AddScoped<IItinerariosService, ItinerariosService>();
    builder.Services.AddScoped<IItinerariosPeriodoService, ItinerariosService>();
    builder.Services.AddScoped<IAbonosService, AbonosService>();
    await using var app = builder.Build();
    app.UseAuthentication();
    app.UseAuthorization();
    app.MapControllers();
    await app.StartAsync();
    try
    {
        var emisor = new EmisorJwt(new ConfigurationBuilder().AddInMemoryCollection(configuracion).Build());
        string Token(string sub, RolIngreso rol) => emisor.Emitir(sub, rol, DateTime.UtcNow).Token;
        using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        HttpRequestMessage Solicitud(HttpMethod metodo, string ruta, string? token, object? cuerpo = null)
        {
            var pedido = new HttpRequestMessage(metodo, ruta);
            if (token is not null) pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (cuerpo is not null) pedido.Content = JsonContent.Create(cuerpo);
            return pedido;
        }
        async Task<(HttpStatusCode Estado, string Texto, string? Location)> Llamar(HttpMethod metodo, string ruta, string? token, object? cuerpo = null)
        {
            using var respuesta = await http.SendAsync(Solicitud(metodo, ruta, token, cuerpo));
            return (respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync(), respuesta.Headers.Location?.ToString());
        }
        var admin = Token("admin-publico", RolIngreso.Administrador);
        var pasajero1 = Token(Publico1, RolIngreso.Pasajero);
        var pasajero2 = Token(Publico2, RolIngreso.Pasajero);
        var cobrador = Token(PublicoCobrador, RolIngreso.Cobrador);
        var cuerpoAsignar = new { correoPasajero = CorreoPasajero1, origenId = Ombues, destinoId = Colonia, tramoIds = new[] { T1, T2 }, mes = "2026-12", unidades = 20 };

        // 401 / 403: la autorización decide antes de llegar al repositorio.
        var rutasAdmin = new (HttpMethod Metodo, string Ruta, object? Cuerpo)[]
        {
            (HttpMethod.Get, $"/api/administracion/abonos/opciones-itinerario?origenId={Ombues}&destinoId={Colonia}&mes=2026-12", null),
            (HttpMethod.Get, $"/api/administracion/abonos/asignaciones?correoPasajero={CorreoPasajero1}", null),
            (HttpMethod.Post, "/api/administracion/abonos/asignaciones", cuerpoAsignar),
            (HttpMethod.Post, "/api/administracion/abonos/asignaciones/x/renovar", new { mes = "2026-12", unidades = 5 }),
            (HttpMethod.Post, "/api/administracion/abonos/asignaciones/x/suspender", null),
            (HttpMethod.Post, "/api/administracion/abonos/asignaciones/x/reactivar", null)
        };
        foreach (var (metodo, ruta, cuerpo) in rutasAdmin)
        {
            var nombre = $"{metodo} {ruta.Split('?')[0]}";
            Verificar((await Llamar(metodo, ruta, null, cuerpo)).Estado == HttpStatusCode.Unauthorized, $"auth: {nombre} sin identidad → 401");
            Verificar((await Llamar(metodo, ruta, "token.invalido.firma", cuerpo)).Estado == HttpStatusCode.Unauthorized, $"auth: {nombre} con token inválido → 401");
            Verificar((await Llamar(metodo, ruta, pasajero1, cuerpo)).Estado == HttpStatusCode.Forbidden, $"auth: {nombre} un pasajero → 403");
            Verificar((await Llamar(metodo, ruta, cobrador, cuerpo)).Estado == HttpStatusCode.Forbidden, $"auth: {nombre} un cobrador → 403");
        }
        Verificar(repo.Escrituras == 0 && repo.Llamadas == 0, "auth: los 401/403 no llegan al repositorio ni cambian datos");
        Verificar((await Llamar(HttpMethod.Get, "/api/abonos", null)).Estado == HttpStatusCode.Unauthorized, "auth: /api/abonos sin identidad → 401");
        Verificar((await Llamar(HttpMethod.Get, "/api/abonos", admin)).Estado == HttpStatusCode.Forbidden, "auth: /api/abonos un administrador → 403");
        Verificar((await Llamar(HttpMethod.Get, "/api/abonos", cobrador)).Estado == HttpStatusCode.Forbidden, "auth: /api/abonos un cobrador → 403");

        // Opciones.
        var opciones = await Llamar(HttpMethod.Get, $"/api/administracion/abonos/opciones-itinerario?origenId={Ombues}&destinoId={Colonia}&mes=2026-12", admin);
        using (var json = JsonDocument.Parse(opciones.Texto))
        {
            var lista = json.RootElement;
            Verificar(opciones.Estado == HttpStatusCode.OK && lista.GetArrayLength() == 2
                && lista[1].GetProperty("tramos")[0].GetProperty("tramoId").GetString() == T1
                && lista[1].GetProperty("tramos")[1].GetProperty("destino").GetProperty("nombre").GetString() == "Colonia"
                && lista[1].GetProperty("transbordo").GetProperty("nombre").GetString() == "Radial de Conchillas"
                && lista[0].GetProperty("transbordo").ValueKind == JsonValueKind.Null,
                "opciones: administrador → 200 con las opciones, sus tramos y el transbordo (JSON camelCase)");
        }
        var sinOpciones = await Llamar(HttpMethod.Get, $"/api/administracion/abonos/opciones-itinerario?origenId={Colonia}&destinoId={Ombues}&mes=2026-12", admin);
        Verificar(sinOpciones.Estado == HttpStatusCode.NotFound && sinOpciones.Texto == "No hay itinerarios entre las paradas indicadas en ese mes.",
            "opciones: sin itinerario → 404 con un mensaje claro");
        Verificar((await Llamar(HttpMethod.Get, $"/api/administracion/abonos/opciones-itinerario?origenId={Ombues}&destinoId={Ombues}&mes=2026-12", admin)).Estado == HttpStatusCode.BadRequest,
            "opciones: origen igual al destino → 400");
        Verificar((await Llamar(HttpMethod.Get, "/api/administracion/abonos/opciones-itinerario", admin)).Estado == HttpStatusCode.BadRequest,
            "opciones: sin paradas → 400");
        Verificar((await Llamar(HttpMethod.Get, $"/api/administracion/abonos/opciones-itinerario?origenId={Ombues}&destinoId={Colonia}", admin)).Estado == HttpStatusCode.BadRequest,
            "opciones: sin mes → 400");
        Verificar((await Llamar(HttpMethod.Get, $"/api/administracion/abonos/opciones-itinerario?origenId={Ombues}&destinoId=inexistente&mes=2026-12", admin)).Estado == HttpStatusCode.NotFound,
            "opciones: parada inexistente → 404");

        // Rechazos de la asignación: código, mensaje y datos intactos.
        var antes = repo.Estado();
        var casos = new (object Cuerpo, HttpStatusCode Esperado, string Texto, string Nombre)[]
        {
            (new { correoPasajero = CorreoPasajero1, origenId = Ombues, destinoId = Colonia, tramoIds = new[] { T1, T2 }, mes = "2026-12", unidades = 0 },
                HttpStatusCode.BadRequest, "Las unidades deben ser un entero entre 1 y 60.", "0 unidades"),
            (new { correoPasajero = CorreoPasajero1, origenId = Ombues, destinoId = Colonia, tramoIds = new[] { T1, T2 }, mes = "2026-12", unidades = 61 },
                HttpStatusCode.BadRequest, "Las unidades deben ser un entero entre 1 y 60.", "61 unidades"),
            (new { correoPasajero = CorreoPasajero1, origenId = Ombues, destinoId = Colonia, tramoIds = new[] { T1, T2 }, mes = "2026-10", unidades = 5 },
                HttpStatusCode.BadRequest, "El mes debe ser el actual o uno futuro.", "mes pasado"),
            (new { correoPasajero = "nadie@example.test", origenId = Ombues, destinoId = Colonia, tramoIds = new[] { T1, T2 }, mes = "2026-12", unidades = 5 },
                HttpStatusCode.NotFound, "No existe un pasajero activo con ese correo.", "pasajero inexistente"),
            (new { correoPasajero = CorreoCobrador, origenId = Ombues, destinoId = Colonia, tramoIds = new[] { T1, T2 }, mes = "2026-12", unidades = 5 },
                HttpStatusCode.NotFound, "No existe un pasajero activo con ese correo.", "cuenta que no es pasajero"),
            (new { correoPasajero = CorreoPasajero1, origenId = Ombues, destinoId = Colonia, tramoIds = new[] { T2, T1 }, mes = "2026-12", unidades = 5 },
                HttpStatusCode.BadRequest, "El itinerario elegido no es una opción entre las paradas indicadas.", "itinerario inválido"),
            (new { correoPasajero = CorreoPasajero1, origenId = Colonia, destinoId = Ombues, tramoIds = new[] { T3 }, mes = "2026-12", unidades = 5 },
                HttpStatusCode.NotFound, "No hay itinerarios entre las paradas indicadas en ese mes.", "sin itinerario")
        };
        foreach (var (cuerpo, esperado, texto, nombre) in casos)
        {
            var respuesta = await Llamar(HttpMethod.Post, "/api/administracion/abonos/asignaciones", admin, cuerpo);
            Verificar(respuesta.Estado == esperado && respuesta.Texto == texto, $"asignar: {nombre} → {(int)esperado} con mensaje");
        }
        Verificar(repo.Estado() == antes && repo.Escrituras == 0, "asignar: todos los rechazos dejaron los datos intactos");

        // Asignar, duplicado, renovar, suspender, reactivar.
        var creado = await Llamar(HttpMethod.Post, "/api/administracion/abonos/asignaciones", admin, cuerpoAsignar);
        string conjuntoId;
        using (var json = JsonDocument.Parse(creado.Texto))
        {
            var raiz = json.RootElement;
            conjuntoId = raiz.GetProperty("id").GetString()!;
            Verificar(creado.Estado == HttpStatusCode.Created && raiz.GetProperty("mes").GetString() == "2026-12"
                && raiz.GetProperty("vigenteDesde").GetString() == "2026-12-01" && raiz.GetProperty("vigenteHasta").GetString() == "2026-12-31"
                && raiz.GetProperty("abonos").GetArrayLength() == 2 && raiz.GetProperty("abonos")[0].GetProperty("iniciales").GetInt32() == 20
                && raiz.GetProperty("abonos")[1].GetProperty("saldo").GetInt32() == 20 && raiz.GetProperty("abonos")[0].GetProperty("estado").GetString() == "activo"
                && raiz.GetProperty("correoPasajero").GetString() == CorreoPasajero1,
                "S2: asignar → 201 con el conjunto, dos abonos de 20 y estado `activo` (JSON camelCase)");
        }
        Verificar(!repo.Abonos.Any(a => creado.Texto.Contains(a.QrOpaco)) && !creado.Texto.Contains("US-") && !creado.Texto.Contains("qrOpaco"),
            "S2: la respuesta del administrador no incluye QR ni identificadores internos de usuario");
        var ubicacionEsperada = "/api/administracion/abonos/asignaciones?correoPasajero=" + CorreoPasajero1;
        Verificar(creado.Location == ubicacionEsperada, "F7: asignar → 201 con Location al listado del pasajero");
        var duplicado = await Llamar(HttpMethod.Post, "/api/administracion/abonos/asignaciones", admin, cuerpoAsignar);
        Verificar(duplicado.Estado == HttpStatusCode.Conflict && duplicado.Texto.Contains("Renovar") && repo.Asignaciones.Count == 1,
            "L5: duplicado → 409 que indica usar Renovar, sin cambios");
        var distinto = await Llamar(HttpMethod.Post, "/api/administracion/abonos/asignaciones", admin,
            new { correoPasajero = CorreoPasajero1, origenId = Ombues, destinoId = Colonia, tramoIds = new[] { T3 }, mes = "2026-12", unidades = 3 });
        Verificar(distinto.Estado == HttpStatusCode.Created && repo.Asignaciones.Count == 2, "L5: otro itinerario en el mismo mes → 201");

        var suspender = await Llamar(HttpMethod.Post, $"/api/administracion/abonos/asignaciones/{conjuntoId}/suspender", admin);
        Verificar(suspender.Estado == HttpStatusCode.OK && JsonDocument.Parse(suspender.Texto).RootElement.GetProperty("abonos")[1].GetProperty("estado").GetString() == "suspendido",
            "L5: suspender → 200 con todos los abonos `suspendido`");
        var reactivar = await Llamar(HttpMethod.Post, $"/api/administracion/abonos/asignaciones/{conjuntoId}/reactivar", admin);
        Verificar(reactivar.Estado == HttpStatusCode.OK && !JsonDocument.Parse(reactivar.Texto).RootElement.GetProperty("suspendida").GetBoolean(), "L5: reactivar → 200 sin suspensión");
        var antesRechazos = repo.Estado();
        Verificar((await Llamar(HttpMethod.Post, "/api/administracion/abonos/asignaciones/no-existe/suspender", admin)).Estado == HttpStatusCode.NotFound, "L5: suspender inexistente → 404");
        Verificar((await Llamar(HttpMethod.Post, "/api/administracion/abonos/asignaciones/no-existe/reactivar", admin)).Estado == HttpStatusCode.NotFound, "L5: reactivar inexistente → 404");
        Verificar((await Llamar(HttpMethod.Post, "/api/administracion/abonos/asignaciones/no-existe/renovar", admin, new { mes = "2026-12", unidades = 5 })).Estado == HttpStatusCode.NotFound, "L3: renovar inexistente → 404");
        Verificar((await Llamar(HttpMethod.Post, $"/api/administracion/abonos/asignaciones/{conjuntoId}/renovar", admin, new { mes = "2026-12", unidades = 61 })).Estado == HttpStatusCode.BadRequest, "L6: renovar con 61 → 400");
        Verificar(repo.Estado() == antesRechazos, "L3/L5: los rechazos de renovar, suspender y reactivar no cambiaron datos");

        var suspenderParaRenovar = await Llamar(HttpMethod.Post, $"/api/administracion/abonos/asignaciones/{conjuntoId}/suspender", admin);
        var renovarSuspendido = await Llamar(HttpMethod.Post, $"/api/administracion/abonos/asignaciones/{conjuntoId}/renovar", admin, new { mes = "2027-01", unidades = 12 });
        Verificar(suspenderParaRenovar.Estado == HttpStatusCode.OK && renovarSuspendido.Estado == HttpStatusCode.Conflict && renovarSuspendido.Texto.Contains("reactivar"),
            "L9: renovar un conjunto suspendido → 409 que pide reactivar primero");
        await Llamar(HttpMethod.Post, $"/api/administracion/abonos/asignaciones/{conjuntoId}/reactivar", admin);
        Verificar((await Llamar(HttpMethod.Post, $"/api/administracion/abonos/asignaciones/{conjuntoId}/renovar", admin, new { unidades = 12 })).Estado == HttpStatusCode.BadRequest,
            "L9: renovar sin mes → 400");
        var renovado = await Llamar(HttpMethod.Post, $"/api/administracion/abonos/asignaciones/{conjuntoId}/renovar", admin, new { mes = "2026-12", unidades = 12 });
        Verificar(renovado.Location == ubicacionEsperada, "F7: renovar → 201 con el mismo Location que asignar");
        string nuevoId;
        using (var json = JsonDocument.Parse(renovado.Texto))
        {
            nuevoId = json.RootElement.GetProperty("id").GetString()!;
            Verificar(renovado.Estado == HttpStatusCode.Created && nuevoId != conjuntoId && json.RootElement.GetProperty("generacion").GetInt32() == 2
                && json.RootElement.GetProperty("abonos")[0].GetProperty("saldo").GetInt32() == 12, "L3: renovar → 201 con un conjunto nuevo y saldo completo");
        }
        var reemplazado = await Llamar(HttpMethod.Post, $"/api/administracion/abonos/asignaciones/{conjuntoId}/renovar", admin, new { mes = "2026-12", unidades = 5 });
        Verificar(reemplazado.Estado == HttpStatusCode.Conflict && (await Llamar(HttpMethod.Post, $"/api/administracion/abonos/asignaciones/{conjuntoId}/suspender", admin)).Estado == HttpStatusCode.Conflict,
            "L3: renovar o suspender un conjunto reemplazado → 409");

        // F-C: un bloqueo de MySQL simulado en el repositorio llega como 409 con mensaje de reintento, no como 500.
        var antesBloqueo = repo.Estado();
        repo.FalloAlReemplazar = new AbonosEscrituraConcurrenteException(new Exception("1213"));
        var renovarBloqueado = await Llamar(HttpMethod.Post, $"/api/administracion/abonos/asignaciones/{nuevoId}/renovar", admin, new { mes = "2026-12", unidades = 5 });
        repo.FalloAlReemplazar = null;
        repo.FalloAlSuspender = new AbonosEscrituraConcurrenteException(new Exception("1205"));
        var suspenderBloqueado = await Llamar(HttpMethod.Post, $"/api/administracion/abonos/asignaciones/{nuevoId}/suspender", admin);
        repo.FalloAlSuspender = null;
        Verificar(renovarBloqueado.Estado == HttpStatusCode.Conflict && renovarBloqueado.Texto.Contains("Reintent")
            && suspenderBloqueado.Estado == HttpStatusCode.Conflict && suspenderBloqueado.Texto.Contains("Reintent") && repo.Estado() == antesBloqueo,
            "F-C: bloqueo o interbloqueo al renovar o suspender → 409 con mensaje de reintento, sin cambios");
        repo.FalloAlSuspender = new InvalidOperationException("otro error");
        Verificar((await Llamar(HttpMethod.Post, $"/api/administracion/abonos/asignaciones/{nuevoId}/suspender", admin)).Estado == HttpStatusCode.InternalServerError,
            "F-C: cualquier otro error del repositorio sigue siendo 500");
        repo.FalloAlSuspender = null;

        var listado = await Llamar(HttpMethod.Get, $"/api/administracion/abonos/asignaciones?correoPasajero={CorreoPasajero1}", admin);
        using (var json = JsonDocument.Parse(listado.Texto))
            Verificar(listado.Estado == HttpStatusCode.OK && json.RootElement.GetArrayLength() == 2 && json.RootElement.EnumerateArray().All(c => c.GetProperty("id").GetString() != conjuntoId),
                "S6: el listado por pasajero trae solo los conjuntos vigentes");
        Verificar((await Llamar(HttpMethod.Get, "/api/administracion/abonos/asignaciones?correoPasajero=nadie@example.test", admin)).Estado == HttpStatusCode.NotFound, "S6: listado de un pasajero inexistente → 404");
        Verificar((await Llamar(HttpMethod.Get, "/api/administracion/abonos/asignaciones", admin)).Estado == HttpStatusCode.BadRequest, "S6: listado sin correo → 400");

        // Pasajero: solo los propios; el QR solo cuando está activo y vigente.
        await Llamar(HttpMethod.Post, "/api/administracion/abonos/asignaciones", admin, new { correoPasajero = CorreoPasajero2, origenId = Ombues, destinoId = Colonia, tramoIds = new[] { T1, T2 }, mes = "2026-11", unidades = 7 });
        var qrPasajero2 = repo.Abonos.Where(a => repo.Asignaciones.Single(s => s.Id == a.AsignacionId).PasajeroId == "US-2").Select(a => a.QrOpaco).ToList();
        var propios = await Llamar(HttpMethod.Get, "/api/abonos", pasajero1);
        using (var json = JsonDocument.Parse(propios.Texto))
        {
            var conjuntos = json.RootElement.GetProperty("conjuntos");
            Verificar(propios.Estado == HttpStatusCode.OK && conjuntos.GetArrayLength() == 2 && !qrPasajero2.Any(propios.Texto.Contains)
                && conjuntos.EnumerateArray().SelectMany(c => c.GetProperty("abonos").EnumerateArray()).All(a =>
                    a.TryGetProperty("iniciales", out _) && a.TryGetProperty("saldo", out _) && a.TryGetProperty("vigenteDesde", out _)
                    && a.TryGetProperty("origen", out _) && a.TryGetProperty("estado", out _) && a.TryGetProperty("qrOpaco", out _) && a.TryGetProperty("motivoQrOculto", out _)),
                "S3: el pasajero → 200 con sus conjuntos y abonos (tramo, vigencia, iniciales, saldo, estado, QR) sin ver los de otro");
            Verificar(conjuntos.EnumerateArray().SelectMany(c => c.GetProperty("abonos").EnumerateArray())
                    .All(a => a.GetProperty("qrOpaco").ValueKind == JsonValueKind.Null && a.GetProperty("motivoQrOculto").GetString()!.StartsWith("El abono es válido desde")),
                "L5: los abonos de un mes futuro llegan con `qrOpaco` nulo y el motivo");
        }
        var propios2 = await Llamar(HttpMethod.Get, "/api/abonos", pasajero2);
        using (var json = JsonDocument.Parse(propios2.Texto))
        {
            var abonos = json.RootElement.GetProperty("conjuntos")[0].GetProperty("abonos");
            Verificar(abonos.GetArrayLength() == 2 && abonos.EnumerateArray().All(a => a.GetProperty("estado").GetString() == "activo" && qrPasajero2.Contains(a.GetProperty("qrOpaco").GetString()!)),
                "S3: el otro pasajero (mes en curso) recibe solo sus QR, con estado `activo`");
        }
        Verificar(repo.UltimoPasajeroConsultado == "US-2", "S3: la identidad consultada sale del `sub` del token");
        await Llamar(HttpMethod.Post, $"/api/administracion/abonos/asignaciones/{repo.Asignaciones.Single(s => s.PasajeroId == "US-2").Id}/suspender", admin);
        var suspendidoPasajero = await Llamar(HttpMethod.Get, "/api/abonos", pasajero2);
        using (var json = JsonDocument.Parse(suspendidoPasajero.Texto))
        {
            var abonos = json.RootElement.GetProperty("conjuntos")[0].GetProperty("abonos").EnumerateArray().ToList();
            Verificar(abonos.All(a => a.GetProperty("estado").GetString() == "suspendido" && a.GetProperty("qrOpaco").ValueKind == JsonValueKind.Null
                && a.GetProperty("motivoQrOculto").GetString() == "El abono está suspendido por la administración."),
                "L5: suspendido, el pasajero recibe estado `suspendido`, QR nulo y el motivo");
        }
    }
    finally { await app.StopAsync(); }
});

// ---------- contratos estáticos y SQL ----------
await Caso("contratos", () =>
{
    Verificar(typeof(AbonosAdministracionController).GetCustomAttribute<AuthorizeAttribute>()?.Roles == "Administrador", "S2b: AbonosAdministracionController exige rol Administrador");
    Verificar(typeof(AbonosController).GetCustomAttribute<AuthorizeAttribute>()?.Roles == "Pasajero", "S3: AbonosController exige rol Pasajero");
    Verificar(Enum.GetNames<EstadoAbono>().OrderBy(n => n).SequenceEqual(["Activo", "Agotado", "Suspendido", "Vencido"]),
        "S2: exactamente los cuatro estados de docs/explanation/mvp.md");
    var hoy = new DateTime(2026, 11, 29);
    var fin = new DateTime(2026, 11, 30);
    Verificar(EstadosAbono.Calcular(false, fin, 5, hoy) == EstadoAbono.Activo && EstadosAbono.Calcular(false, fin, 0, hoy) == EstadoAbono.Agotado
        && EstadosAbono.Calcular(true, fin, 5, hoy) == EstadoAbono.Suspendido && EstadosAbono.Calcular(true, fin, 0, hoy) == EstadoAbono.Suspendido
        && EstadosAbono.Calcular(true, fin, 5, fin.AddDays(1)) == EstadoAbono.Vencido && EstadosAbono.Calcular(false, fin, 0, fin.AddDays(1)) == EstadoAbono.Vencido
        && EstadosAbono.Calcular(false, fin, 5, fin) == EstadoAbono.Activo,
        "S2: estado derivado (vencido > suspendido > agotado > activo; el último día del mes aún es activo)");

    using var contexto = new API_Berruti.Data.BerrutiDbContext(new DbContextOptionsBuilder<API_Berruti.Data.BerrutiDbContext>()
        .UseMySQL("server=localhost;port=3306;database=berrutilocal;user=berruti_app;password=sin-conexion").Options);
    var modelo = contexto.GetService<IDesignTimeModel>().Model;
    var abono = modelo.FindEntityType(typeof(Abono))!;
    var asignacion = modelo.FindEntityType(typeof(AsignacionAbonos))!;
    var checks = abono.GetCheckConstraints().Select(c => c.Sql).ToList();
    Verificar(checks.Contains("saldo >= 0 AND saldo <= iniciales") && checks.Contains("iniciales >= 1 AND iniciales <= 60") && checks.Contains("extremo_a_id <> extremo_b_id"),
        "S2/F5: el esquema impone 0 <= saldo <= iniciales, 1 <= iniciales <= 60 y extremos distintos");
    Verificar(abono.GetIndexes().Any(i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual([nameof(Abono.QrOpaco)])),
        "S2: el QR opaco del abono es único en el esquema");
    Verificar(asignacion.GetIndexes().Any(i => i.IsUnique && i.Properties.Select(p => p.Name)
        .SequenceEqual([nameof(AsignacionAbonos.PasajeroId), nameof(AsignacionAbonos.ClaveItinerario), nameof(AsignacionAbonos.VigenteDesde), nameof(AsignacionAbonos.Vigente)])),
        "L9: el índice único (pasajero, itinerario, mes, vigente) impide dos conjuntos vigentes del mismo itinerario y mes (los reemplazados llevan vigente NULL)");
    Verificar(!asignacion.GetIndexes().Any(i => i.IsUnique && i.Properties.Any(p => p.Name == nameof(AsignacionAbonos.Generacion))),
        "L9: la generación ya no es parte de la unicidad");
    Verificar(asignacion.FindProperty(nameof(AsignacionAbonos.Vigente))!.IsNullable
        && asignacion.GetCheckConstraints().Any(c => c.Sql.Contains("vigente") && c.Sql.Contains("reemplazada_utc")),
        "L9: `vigente` admite NULL y un CHECK lo mantiene coherente con `reemplazada_utc`");

    // El script SQL versionado refleja el mismo esquema (la migración no se aplicó a ninguna base compartida).
    var raiz = AppContext.BaseDirectory;
    while (raiz is not null && !Directory.Exists(Path.Combine(raiz, "scripts", "database"))) raiz = Path.GetDirectoryName(raiz);
    var scripts = Directory.GetFiles(Path.Combine(raiz!, "scripts", "database"), "*_AbonosAsignacion*.sql");
    var sql = scripts.Length == 1 ? File.ReadAllText(scripts[0]) : string.Empty;
    Verificar(scripts.Length == 1 && sql.Contains("iniciales >= 1 AND iniciales <= 60") && sql.Contains("`uq_asignacion_abonos_vigente`") && !sql.Contains("uq_asignacion_abonos_generacion"),
        "F5/L9: el script SQL generado trae el CHECK de 60 unidades y el índice único de conjuntos vigentes");
    Verificar(!asignacion.GetProperties().Concat(abono.GetProperties()).Any(p => p.Name.Contains("Estado")), "S2: el estado no se guarda (se deriva de suspensión, fecha y saldo)");
    return Task.CompletedTask;
});

Console.WriteLine($"{comprobaciones - fallos}/{comprobaciones} PASS");
return fallos == 0 ? 0 : 1;

// ---------- dobles ----------
sealed class RelojPrueba(DateTime inicial) : TimeProvider
{
    private long _ticks = inicial.Ticks;
    public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);
    public void Definir(DateTime utc) => Interlocked.Exchange(ref _ticks, utc.Ticks);
}

// Repositorio de la búsqueda de itinerarios de MVP-003 con servicios que se repiten todos los días.
sealed class FakeBusquedaItinerarios((string Id, string Nombre)[] paradas, (string Id, string Origen, string Destino)[] tramos,
    (string TramoId, TimeSpan Salida, TimeSpan Duracion)[] plantillas, Dictionary<string, (DateTime Desde, DateTime Hasta)>? ventanas = null) : IBusquedaItinerariosRepository
{
    public int ConsultasDeServicios { get; private set; }
    public int ConsultasDeTarifas { get; private set; }
    public Task<List<Parada>> ListarParadasAsync() => Task.FromResult(paradas.Select(p => new Parada { Id = p.Id, Nombre = p.Nombre }).ToList());
    public Task<List<Tramo>> ListarTramosAsync() => Task.FromResult(tramos.Select(t => new Tramo { Id = t.Id, OrigenId = t.Origen, DestinoId = t.Destino }).ToList());
    public Task<List<Servicio>> ListarServiciosAsync(DateTime desde, DateTime hasta)
    {
        ConsultasDeServicios++;
        var servicios = new List<Servicio>();
        for (var dia = desde.Date; dia < hasta; dia = dia.AddDays(1))
            foreach (var plantilla in plantillas.Where(p => ventanas is null || !ventanas.TryGetValue(p.TramoId, out var v) || (dia >= v.Desde && dia <= v.Hasta)))
                servicios.Add(new Servicio
                {
                    Id = $"srv-{plantilla.TramoId}-{dia:yyyyMMdd}", TramoId = plantilla.TramoId, Salida = dia + plantilla.Salida,
                    Llegada = dia + plantilla.Salida + plantilla.Duracion, Capacidad = 40, PoliticaAsiento = PoliticaAsiento.SinAsiento
                });
        return Task.FromResult(servicios);
    }
    public Task<List<Tarifa>> ListarTarifasVigentesAsync(DateTime dia)
    {
        ConsultasDeTarifas++;
        return ListarTarifas();
    }
    public Task<List<Tarifa>> ListarTarifasDelPeriodoAsync(DateTime desde, DateTime hasta)
    {
        ConsultasDeTarifas++;
        return ListarTarifas();
    }
    private Task<List<Tarifa>> ListarTarifas() =>
        Task.FromResult(tramos.Select(t => new Tarifa { TramoId = t.Id, Importe = 100m, VigenteDesde = new DateTime(2020, 1, 1), VigenteHasta = new DateTime(2099, 12, 31) }).ToList());
}

sealed record UsuarioFake(string Id, string IdentificadorPublico, string Correo, string Rol);
sealed record AuditoriaFake(string ActorPublico, DateTime FechaUtc, string Accion, string ObjetivoPublico, string Detalle);

sealed class ServicioAbonosControllerFalso : IAbonosService
{
    public int Llamadas { get; private set; }
    public string? Actor { get; private set; }

    private Task<AsignacionAbonosDto> Mutacion(string actor)
    {
        Llamadas++;
        Actor = actor;
        return Task.FromResult(new AsignacionAbonosDto());
    }

    public Task<AsignacionAbonosDto> AsignarAsync(AsignarAbonosRequestDto solicitud, string actorIdentificadorPublico, CancellationToken cancellationToken = default) => Mutacion(actorIdentificadorPublico);
    public Task<AsignacionAbonosDto> RenovarAsync(string asignacionId, RenovarAbonosRequestDto solicitud, string actorIdentificadorPublico, CancellationToken cancellationToken = default) => Mutacion(actorIdentificadorPublico);
    public Task<AsignacionAbonosDto> SuspenderAsync(string asignacionId, string actorIdentificadorPublico, CancellationToken cancellationToken = default) => Mutacion(actorIdentificadorPublico);
    public Task<AsignacionAbonosDto> ReactivarAsync(string asignacionId, string actorIdentificadorPublico, CancellationToken cancellationToken = default) => Mutacion(actorIdentificadorPublico);
    public Task<IReadOnlyList<OpcionItinerarioAbonoDto>> ListarOpcionesAsync(string? origenId, string? destinoId, string? mes, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<AsignacionAbonosDto>> ListarDePasajeroAsync(string? correoPasajero, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<ListaAbonosPasajeroDto> ListarPropiosAsync(string identificadorPublico, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}

// Emula el esquema: la clave única (pasajero, itinerario, mes, generación), el reemplazo condicional y la atomicidad
// de «conjunto + abonos». Devuelve copias, como lo haría una lectura a la base.
sealed class FakeAbonosRepository : IAbonosRepository
{
    private readonly object _gate = new();
    private int _llegadas;
    private readonly TaskCompletionSource _ambos = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public List<UsuarioFake> Usuarios { get; } = [];
    public Dictionary<string, string> Paradas { get; } = [];
    public List<AsignacionAbonos> Asignaciones { get; } = [];
    public List<Abono> Abonos { get; } = [];
    public List<AuditoriaFake> Auditorias { get; } = [];
    public int Escrituras { get; private set; }
    public int Llamadas { get; private set; }
    public bool ExigirLlegadaSimultanea { get; set; }
    public string? UltimoPasajeroConsultado { get; private set; }

    public string Estado()
    {
        lock (_gate) return JsonSerializer.Serialize(new { Asignaciones, Abonos, Auditorias });
    }

    private static AsignacionAbonos Copia(AsignacionAbonos a) => new()
    {
        Id = a.Id, PasajeroId = a.PasajeroId, OrigenId = a.OrigenId, DestinoId = a.DestinoId, ClaveItinerario = a.ClaveItinerario,
        VigenteDesde = a.VigenteDesde, VigenteHasta = a.VigenteHasta, Generacion = a.Generacion, Suspendida = a.Suspendida,
        CreadoUtc = a.CreadoUtc, ReemplazadaUtc = a.ReemplazadaUtc, Vigente = a.Vigente
    };

    private static Abono Copia(Abono a) => new()
    {
        Id = a.Id, AsignacionId = a.AsignacionId, Orden = a.Orden, ExtremoAId = a.ExtremoAId, ExtremoBId = a.ExtremoBId,
        Iniciales = a.Iniciales, Saldo = a.Saldo, QrOpaco = a.QrOpaco
    };

    private PasajeroAbonos? Pasajero(Func<UsuarioFake, bool> filtro)
    {
        var usuario = Usuarios.FirstOrDefault(u => u.Rol == "Pasajero" && filtro(u));
        return usuario is null ? null : new PasajeroAbonos(usuario.Id, usuario.IdentificadorPublico, usuario.Correo);
    }

    public Task<PasajeroAbonos?> BuscarPasajeroPorCorreoAsync(string correo, CancellationToken cancellationToken = default)
    {
        lock (_gate) { Llamadas++; return Task.FromResult(Pasajero(u => u.Correo == correo)); }
    }

    public Task<PasajeroAbonos?> BuscarPasajeroPorIdentificadorPublicoAsync(string identificadorPublico, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Llamadas++;
            UltimoPasajeroConsultado = Usuarios.FirstOrDefault(u => u.IdentificadorPublico == identificadorPublico && u.Rol == "Pasajero")?.Id;
            return Task.FromResult(Pasajero(u => u.IdentificadorPublico == identificadorPublico));
        }
    }

    public Task<Dictionary<string, string>> NombresDeParadasAsync(IEnumerable<string> paradaIds, CancellationToken cancellationToken = default)
    {
        lock (_gate) { Llamadas++; return Task.FromResult(paradaIds.Distinct().Where(Paradas.ContainsKey).ToDictionary(id => id, id => Paradas[id])); }
    }

    public Task<AsignacionAbonos?> BuscarVigenteAsync(string pasajeroId, string claveItinerario, DateTime primerDiaDelMes, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Llamadas++;
            var a = Asignaciones.FirstOrDefault(x => x.PasajeroId == pasajeroId && x.ClaveItinerario == claveItinerario && x.VigenteDesde == primerDiaDelMes && x.ReemplazadaUtc is null);
            return Task.FromResult(a is null ? null : Copia(a));
        }
    }

    public Task<AsignacionAbonosRegistro?> BuscarAsignacionAsync(string asignacionId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Llamadas++;
            var a = Asignaciones.FirstOrDefault(x => x.Id == asignacionId);
            return Task.FromResult(a is null ? null : new AsignacionAbonosRegistro(Copia(a), Usuarios.Single(u => u.Id == a.PasajeroId).Correo,
                Usuarios.Single(u => u.Id == a.PasajeroId).IdentificadorPublico,
                Abonos.Where(x => x.AsignacionId == a.Id).OrderBy(x => x.Orden).Select(Copia).ToList()));
        }
    }

    public Task<IReadOnlyList<AsignacionAbonosRegistro>> ListarVigentesDePasajeroAsync(PasajeroAbonos pasajero, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Llamadas++;
            IReadOnlyList<AsignacionAbonosRegistro> lista = Asignaciones.Where(a => a.PasajeroId == pasajero.Id && a.ReemplazadaUtc is null)
                .Select(a => new AsignacionAbonosRegistro(Copia(a), pasajero.Correo, pasajero.IdentificadorPublico,
                    Abonos.Where(x => x.AsignacionId == a.Id).OrderBy(x => x.Orden).Select(Copia).ToList())).ToList();
            return Task.FromResult(lista);
        }
    }

    // Emula el índice único (pasajero, itinerario, mes, vigente): vigente es 1 o NULL, y los NULL no chocan entre sí.
    private bool ExisteVigente(AsignacionAbonos a, string? exceptoId = null) => Asignaciones.Any(x => x.Id != exceptoId && x.Vigente == true
        && x.PasajeroId == a.PasajeroId && x.ClaveItinerario == a.ClaveItinerario && x.VigenteDesde == a.VigenteDesde);

    private async Task Llegar()
    {
        if (!ExigirLlegadaSimultanea) return;
        if (Interlocked.Increment(ref _llegadas) == 2) _ambos.SetResult();
        await _ambos.Task;
    }

    public async Task<bool> CrearAsync(AsignacionAbonos asignacion, IReadOnlyList<Abono> abonos, string actorIdentificadorPublico,
        string objetivoIdentificadorPublico, DateTime fechaUtc, CancellationToken cancellationToken = default)
    {
        await Llegar();
        lock (_gate)
        {
            if (ExisteVigente(asignacion)) return false;
            Asignaciones.Add(Copia(asignacion));
            Abonos.AddRange(abonos.Select(Copia));
            Auditorias.Add(new AuditoriaFake(actorIdentificadorPublico, fechaUtc, "asignar_abonos", objetivoIdentificadorPublico,
                $"generacion={asignacion.Generacion};abonos={abonos.Count};unidades={abonos.FirstOrDefault()?.Iniciales ?? 0}"));
            Escrituras++;
            return true;
        }
    }

    public async Task<ResultadoReemplazo> ReemplazarAsync(string asignacionId, AsignacionAbonos nueva, IReadOnlyList<Abono> abonos,
        DateTime ahoraUtc, string actorIdentificadorPublico, string objetivoIdentificadorPublico, CancellationToken cancellationToken = default)
    {
        await Llegar();
        if (FalloAlReemplazar is not null) throw FalloAlReemplazar;
        lock (_gate)
        {
            var actual = Asignaciones.FirstOrDefault(a => a.Id == asignacionId && a.ReemplazadaUtc is null && !a.Suspendida);
            if (actual is null) return ResultadoReemplazo.YaReemplazado;
            // La transacción real marca el viejo (vigente = NULL) antes de insertar; el reemplazado no cuenta como duplicado.
            if (ExisteVigente(nueva, asignacionId)) return ResultadoReemplazo.ItinerarioDuplicado;
            actual.ReemplazadaUtc = ahoraUtc;
            actual.Vigente = null;
            Asignaciones.Add(Copia(nueva));
            Abonos.AddRange(abonos.Select(Copia));
            Auditorias.Add(new AuditoriaFake(actorIdentificadorPublico, ahoraUtc, "renovar_abonos", objetivoIdentificadorPublico,
                $"generacion={nueva.Generacion};abonos={abonos.Count};unidades={abonos.FirstOrDefault()?.Iniciales ?? 0}"));
            Escrituras++;
            return ResultadoReemplazo.Reemplazado;
        }
    }

    // Si otra operación reemplazó el conjunto entre la lectura y la escritura, no hay filas afectadas.
    public Action? AntesDeSuspender { get; set; }
    // Simula un error de escritura del repositorio real (p. ej. bloqueo o interbloqueo de MySQL).
    public Exception? FalloAlReemplazar { get; set; }
    public Exception? FalloAlSuspender { get; set; }

    public Task<bool> EstablecerSuspensionAsync(string asignacionId, bool suspendida, string actorIdentificadorPublico,
        string objetivoIdentificadorPublico, DateTime fechaUtc, CancellationToken cancellationToken = default)
    {
        AntesDeSuspender?.Invoke();
        if (FalloAlSuspender is not null) throw FalloAlSuspender;
        lock (_gate)
        {
            var a = Asignaciones.FirstOrDefault(x => x.Id == asignacionId && x.ReemplazadaUtc is null);
            if (a is null) return Task.FromResult(false);
            if (a.Suspendida == suspendida) return Task.FromResult(true);
            a.Suspendida = suspendida;
            Auditorias.Add(new AuditoriaFake(actorIdentificadorPublico, fechaUtc,
                suspendida ? "suspender_abonos" : "reactivar_abonos", objetivoIdentificadorPublico,
                suspendida ? "estado=suspendido" : "estado=activo"));
            Escrituras++;
            return Task.FromResult(true);
        }
    }
}

// Repositorio de búsqueda que sirve los servicios y tarifas de un escenario demo ya construido.
sealed class EscenarioBusqueda(API_Berruti.Data.EscenarioOperativo escenario) : IBusquedaItinerariosRepository
{
    public Task<List<Parada>> ListarParadasAsync() => Task.FromResult(escenario.Paradas.ToList());
    public Task<List<Tramo>> ListarTramosAsync() => Task.FromResult(escenario.Tramos.ToList());
    public Task<List<Servicio>> ListarServiciosAsync(DateTime desde, DateTime hasta) =>
        Task.FromResult(escenario.Servicios.Where(s => s.Salida >= desde && s.Salida < hasta).ToList());
    public Task<List<Tarifa>> ListarTarifasVigentesAsync(DateTime dia) =>
        Task.FromResult(escenario.Tarifas.Where(t => t.VigenteDesde <= dia && t.VigenteHasta >= dia).ToList());
    public Task<List<Tarifa>> ListarTarifasDelPeriodoAsync(DateTime desde, DateTime hasta) =>
        Task.FromResult(escenario.Tarifas.Where(t => t.VigenteDesde <= hasta && t.VigenteHasta >= desde).ToList());
}

static class AbonosServiceTestExtensions
{
    private const string ActorPublico = "admin-publico-1";

    public static Task<AsignacionAbonosDto> AsignarAsync(this AbonosService service, AsignarAbonosRequestDto solicitud, CancellationToken cancellationToken = default) =>
        service.AsignarAsync(solicitud, ActorPublico, cancellationToken);

    public static Task<AsignacionAbonosDto> RenovarAsync(this AbonosService service, string asignacionId, RenovarAbonosRequestDto solicitud, CancellationToken cancellationToken = default) =>
        service.RenovarAsync(asignacionId, solicitud, ActorPublico, cancellationToken);

    public static Task<AsignacionAbonosDto> SuspenderAsync(this AbonosService service, string asignacionId, CancellationToken cancellationToken = default) =>
        service.SuspenderAsync(asignacionId, ActorPublico, cancellationToken);

    public static Task<AsignacionAbonosDto> ReactivarAsync(this AbonosService service, string asignacionId, CancellationToken cancellationToken = default) =>
        service.ReactivarAsync(asignacionId, ActorPublico, cancellationToken);
}

sealed class DemoSeedEnvironment(string environmentName) : IHostEnvironment
{
    public string EnvironmentName { get; set; } = environmentName;
    public string ApplicationName { get; set; } = "AbonoAssignment";
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
}

// FIN-044: la autenticación consulta la versión de credencial; estas cuentas ficticias nunca restablecieron su contraseña.
sealed class VersionesSinCambios : API_Berruti.Repositories.Authentication.IVersionesCredencialRepository
{
    public Task<int?> ConsultarAsync(string identificadorPublico, CancellationToken cancellationToken) => Task.FromResult<int?>(0);
}
