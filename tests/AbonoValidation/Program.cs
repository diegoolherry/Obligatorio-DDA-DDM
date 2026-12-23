using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using API_Berruti.Controllers.Operational;
using API_Berruti.DTOs.Authentication;
using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Operational;
using API_Berruti.Security.Authentication;
using API_Berruti.Services.Location;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MySql.EntityFrameworkCore.Extensions;

// MVP-006 T2b: pruebas deterministas, sin MySQL. El servicio y el controller reales validan abonos contra un repositorio
// en memoria cuyo descuento condicional emula el UPDATE atómico; el SQL real y la concurrencia en MySQL las cubre
// tests/MySqlAbonos (base de prueba dedicada, no se ejecuta aquí). Proyecto aparte de AbonoAssignment: aquella suite es
// de asignación (T2a, administrador) y esta de validación del cobrador, con otros dobles.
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

// Reloj: 2026-11-29 15:00 UTC = 12:00 en Montevideo (UTC-3), mes en curso 2026-11.
var ahora = new DateTime(2026, 11, 29, 15, 0, 0, DateTimeKind.Utc);
var zona = TimeZoneInfo.FindSystemTimeZoneById("America/Montevideo");
var parametros = new ParametrosUbicacion { ZonaHoraria = zona };

const string Ombues = "parada-ombues", Radial = "parada-radial", Colonia = "parada-colonia";
const string SvcOmbuesRadial = "00000000-0000-0000-0000-0000000000a1";   // tramo Ombúes → Radial
const string SvcRadialColonia = "00000000-0000-0000-0000-0000000000a2";  // tramo Radial → Colonia
const string SvcRadialOmbues = "00000000-0000-0000-0000-0000000000a3";   // tramo Radial → Ombúes (sentido contrario)
const string SvcOmbuesColonia = "00000000-0000-0000-0000-0000000000a4";  // directo Ombúes → Colonia (otro par)
const string SvcSinAsignar = "00000000-0000-0000-0000-0000000000a5";
const string CobradorPublico = "cobrador-publico-1";
var qrTicket = new string('A', 64);
var qrAbono1 = new string('1', 64);       // conjunto vigente de noviembre, Ombúes–Radial, 17 de 20
var qrAbono2 = new string('2', 64);       // mismo conjunto, Radial–Colonia, 20 de 20
var qrAgotado = new string('3', 64);      // saldo 0
var qrUltima = new string('4', 64);       // saldo configurable en cada caso
var qrSuspendido = new string('5', 64);   // conjunto suspendido, 10 de 20
var qrOctubre = new string('6', 64);      // conjunto de octubre (mes terminado)
var qrDiciembre = new string('7', 64);    // conjunto de diciembre (aún no comenzó)
var qrReemplazado = new string('8', 64);  // conjunto reemplazado por una renovación
var qrSuspAgotado = new string('9', 64);  // suspendido y agotado
var qrDesconocido = new string('F', 64);

var nov1 = new DateTime(2026, 11, 1);
var nov30 = new DateTime(2026, 11, 30);

static AbonoRegistroValidacion Abono(string id, int orden, string a, string nombreA, string b, string nombreB, int iniciales, int saldo,
    DateTime desde, DateTime hasta, bool suspendida = false, bool vigente = true) =>
    new(id, orden, a, nombreA, b, nombreB, iniciales, saldo, desde, hasta, suspendida, vigente);

AbonoRegistroValidacion OmbuesRadial(string id, int saldo, bool suspendida = false, bool vigente = true) =>
    Abono(id, 1, Ombues, "Ombúes", Radial, "Radial de Conchillas", 20, saldo, nov1, nov30, suspendida, vigente);

FakeAbonosValidacionRepository NuevoRepoAbonos()
{
    var repo = new FakeAbonosValidacionRepository();
    repo.Servicios[SvcOmbuesRadial] = new(Ombues, Radial);
    repo.Servicios[SvcRadialColonia] = new(Radial, Colonia);
    repo.Servicios[SvcRadialOmbues] = new(Radial, Ombues);
    repo.Servicios[SvcOmbuesColonia] = new(Ombues, Colonia);
    repo.Servicios[SvcSinAsignar] = new(Ombues, Radial);
    repo.Agregar(qrAbono1, OmbuesRadial("AB-1", 17));
    repo.Agregar(qrAbono2, Abono("AB-2", 2, Radial, "Radial de Conchillas", Colonia, "Colonia", 20, 20, nov1, nov30));
    repo.Agregar(qrAgotado, OmbuesRadial("AB-3", 0));
    repo.Agregar(qrUltima, OmbuesRadial("AB-4", 1));
    repo.Agregar(qrSuspendido, OmbuesRadial("AB-5", 10, suspendida: true));
    repo.Agregar(qrOctubre, Abono("AB-6", 1, Ombues, "Ombúes", Radial, "Radial de Conchillas", 20, 8, new DateTime(2026, 10, 1), new DateTime(2026, 10, 31)));
    repo.Agregar(qrDiciembre, Abono("AB-7", 1, Ombues, "Ombúes", Radial, "Radial de Conchillas", 20, 20, new DateTime(2026, 12, 1), new DateTime(2026, 12, 31)));
    repo.Agregar(qrReemplazado, OmbuesRadial("AB-8", 12, vigente: false));
    repo.Agregar(qrSuspAgotado, OmbuesRadial("AB-9", 0, suspendida: true));
    return repo;
}

FakeTicketsRepository NuevoRepoTickets()
{
    var repo = new FakeTicketsRepository { CobradorId = "US-9" };
    foreach (var servicio in new[] { SvcOmbuesRadial, SvcRadialColonia, SvcRadialOmbues, SvcOmbuesColonia }) repo.Asignar("US-9", servicio);
    repo.Agregar(new TicketRegistro("TI-1", qrTicket, null, 1, SvcOmbuesRadial, "tramo-1", "Ombúes", "Radial de Conchillas",
        new DateTime(2026, 11, 29, 14, 0, 0), new DateTime(2026, 11, 29, 15, 0, 0), PoliticaAsiento.SinAsiento, null));
    return repo;
}

TicketsService NuevoServicio(FakeTicketsRepository tickets, FakeAbonosValidacionRepository abonos, RelojPrueba reloj,
    FakeValidacionesProcesadasRepository? procesadas = null) =>
    new(tickets, reloj, parametros, abonos, procesadas);

ValidarTicketRequestDto Escaneo(string qr, string servicioId, string? idValidacion = null) =>
    new() { QrOpaco = qr, ServicioId = servicioId, IdValidacion = idValidacion };

// Mismo serializador que la API (camelCase, enums como texto): compara los cuerpos que verían los clientes.
var opcionesJson = new JsonSerializerOptions(JsonSerializerDefaults.Web);
opcionesJson.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
string Cuerpo(ResultadoValidacionTicketDto r) => JsonSerializer.Serialize(r, opcionesJson);

bool SinCambios(List<(string Qr, int Saldo)> antes, FakeAbonosValidacionRepository repo) => antes.All(x => repo.Saldo(x.Qr) == x.Saldo);

// ---------- S4: un escaneo válido descuenta exactamente una unidad solo del abono del tramo ----------
await Caso("S4", async () =>
{
    var abonos = NuevoRepoAbonos();
    var servicio = NuevoServicio(NuevoRepoTickets(), abonos, new RelojPrueba(ahora));
    var antes = abonos.Saldos();
    var resultado = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial));
    Verificar(resultado.Tipo == TipoCodigoValidado.Abono && resultado.Abono?.Resultado == ResultadoValidacionAbono.Valido,
        "S4: un abono del tramo elegido es válido (tipo abono)");
    Verificar(resultado.Abono!.Saldo == 16 && resultado.Abono.Iniciales == 20,
        "S4: la respuesta trae el saldo restante y las iniciales (17 → «16 de 20»)");
    Verificar(resultado.Abono.AbonoId == "AB-1" && resultado.Abono.Orden == 1 && resultado.Abono.OrigenNombre == "Ombúes"
        && resultado.Abono.DestinoNombre == "Radial de Conchillas"
        && resultado.Abono.VigenteDesde == new DateOnly(2026, 11, 1) && resultado.Abono.VigenteHasta == new DateOnly(2026, 11, 30),
        "S4: describe el abono (tramo y mes)");
    Verificar(resultado.Resultado is null && resultado.Ticket is null && resultado.UsadoUtc is null,
        "S4: los campos de ticket quedan vacíos con un abono");
    Verificar(abonos.Saldo(qrAbono1) == 16 && abonos.Saldo(qrAbono2) == 20,
        "S4: solo se descontó una unidad del abono escaneado; el otro abono del conjunto no cambió");
    Verificar(antes.Where(x => x.Qr != qrAbono1).All(x => abonos.Saldo(x.Qr) == x.Saldo), "S4: ningún otro abono cambió de saldo");

    var segundo = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial));
    Verificar(segundo.Abono?.Resultado == ResultadoValidacionAbono.Valido && segundo.Abono.Saldo == 15 && abonos.Saldo(qrAbono1) == 15,
        "S4: cada escaneo válido descuenta una unidad (un abono no es de un solo uso)");

    var tramo2 = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono2, SvcRadialColonia));
    Verificar(tramo2.Abono?.Resultado == ResultadoValidacionAbono.Valido && tramo2.Abono.Saldo == 19 && tramo2.Abono.Orden == 2
        && abonos.Saldo(qrAbono2) == 19 && abonos.Saldo(qrAbono1) == 15,
        "S4: el segundo abono del conjunto se descuenta solo en su propio tramo");
});

// ---------- RN-13: el par de paradas sirve en ambos sentidos ----------
await Caso("sentidos", async () =>
{
    var abonos = NuevoRepoAbonos();
    var servicio = NuevoServicio(NuevoRepoTickets(), abonos, new RelojPrueba(ahora));
    var vuelta = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcRadialOmbues));
    Verificar(vuelta.Abono?.Resultado == ResultadoValidacionAbono.Valido && vuelta.Abono.Saldo == 16 && abonos.Saldo(qrAbono1) == 16,
        "RN-13: el abono Ombúes–Radial también es válido en el tramo Radial → Ombúes");
});

// ---------- S5: tramo incorrecto no descuenta ----------
await Caso("tramo-incorrecto", async () =>
{
    var abonos = NuevoRepoAbonos();
    var servicio = NuevoServicio(NuevoRepoTickets(), abonos, new RelojPrueba(ahora));
    var antes = abonos.Saldos();
    var otroTramo = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcRadialColonia));
    Verificar(otroTramo.Tipo == TipoCodigoValidado.Abono && otroTramo.Abono?.Resultado == ResultadoValidacionAbono.TramoIncorrecto
        && otroTramo.Abono.OrigenNombre == "Ombúes" && otroTramo.Abono.Saldo == 17 && otroTramo.Abono.Iniciales == 20,
        "S5: el abono de otro tramo → tramoIncorrecto, con su propio par y saldo sin cambios");
    Verificar(SinCambios(antes, abonos), "S5: tramo incorrecto no cambia ningún saldo");
    var directo = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesColonia));
    Verificar(directo.Abono?.Resultado == ResultadoValidacionAbono.TramoIncorrecto && SinCambios(antes, abonos),
        "S5: el tramo directo Ombúes → Colonia no es el par Ombúes–Radial del abono");
    var correcto = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial));
    Verificar(correcto.Abono?.Resultado == ResultadoValidacionAbono.Valido && abonos.Saldo(qrAbono1) == 16,
        "S5: después, en su tramo, el mismo abono sigue siendo válido");
    var sinTramo = await NuevoServicio(NuevoRepoTickets().ConAsignacion("US-9", "servicio-sin-tramo"), abonos, new RelojPrueba(ahora))
        .ValidarAsync(CobradorPublico, Escaneo(qrAbono2, "servicio-sin-tramo"));
    Verificar(sinTramo.Abono?.Resultado == ResultadoValidacionAbono.TramoIncorrecto && abonos.Saldo(qrAbono2) == 20 && abonos.Descuentos == 1,
        "S5: un servicio sin tramo conocido nunca descuenta (tramoIncorrecto)");
});

// ---------- S5: sin saldo, vencido, suspendido ----------
await Caso("rechazos", async () =>
{
    var abonos = NuevoRepoAbonos();
    var servicio = NuevoServicio(NuevoRepoTickets(), abonos, new RelojPrueba(ahora));
    var antes = abonos.Saldos();
    async Task<AbonoValidadoDto> Escanear(string qr) => (await servicio.ValidarAsync(CobradorPublico, Escaneo(qr, SvcOmbuesRadial))).Abono!;

    var agotado = await Escanear(qrAgotado);
    Verificar(agotado.Resultado == ResultadoValidacionAbono.SinSaldo && agotado.Saldo == 0 && agotado.Iniciales == 20,
        "S5: abono agotado → sinSaldo, saldo 0");
    var otraVez = await Escanear(qrAgotado);
    Verificar(otraVez.Resultado == ResultadoValidacionAbono.SinSaldo && abonos.Saldo(qrAgotado) == 0,
        "S5: reintentar un abono agotado sigue rechazado y el saldo nunca es negativo");

    var octubre = await Escanear(qrOctubre);
    Verificar(octubre.Resultado == ResultadoValidacionAbono.Vencido && octubre.VigenteHasta == new DateOnly(2026, 10, 31) && octubre.Saldo == 8,
        "S5: abono de un mes terminado → vencido, con su vigencia");
    var diciembre = await Escanear(qrDiciembre);
    Verificar(diciembre.Resultado == ResultadoValidacionAbono.NoVigente && diciembre.VigenteDesde == new DateOnly(2026, 12, 1) && diciembre.Saldo == 20,
        "S5/L15: abono de un mes que aún no comenzó → noVigente, con vigenteDesde 2026-12-01 y sin cambiar el saldo");
    var reemplazado = await Escanear(qrReemplazado);
    Verificar(reemplazado.Resultado == ResultadoValidacionAbono.Vencido && reemplazado.Saldo == 12,
        "S5: abono de un conjunto reemplazado por una renovación → vencido");

    var suspendido = await Escanear(qrSuspendido);
    Verificar(suspendido.Resultado == ResultadoValidacionAbono.Suspendido && suspendido.Saldo == 10,
        "S5: abono de un conjunto suspendido → suspendido");

    Verificar(SinCambios(antes, abonos), "S5: ningún rechazo cambió ningún saldo");
    Verificar(abonos.Descuentos == 0, "S5: ningún rechazo descontó nada");
});

// ---------- prioridad de los rechazos ----------
await Caso("prioridad", async () =>
{
    var abonos = NuevoRepoAbonos();
    var servicio = NuevoServicio(NuevoRepoTickets(), abonos, new RelojPrueba(ahora));
    var suspendidoYAgotado = (await servicio.ValidarAsync(CobradorPublico, Escaneo(qrSuspAgotado, SvcOmbuesRadial))).Abono!;
    Verificar(suspendidoYAgotado.Resultado == ResultadoValidacionAbono.Suspendido, "prioridad: suspendido y agotado → suspendido");
    abonos.Reemplazar(qrSuspendido);
    var vencidoYSuspendido = (await servicio.ValidarAsync(CobradorPublico, Escaneo(qrSuspendido, SvcOmbuesRadial))).Abono!;
    Verificar(vencidoYSuspendido.Resultado == ResultadoValidacionAbono.Vencido, "prioridad: reemplazado y suspendido → vencido");
    var ajenoYAgotado = (await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAgotado, SvcRadialColonia))).Abono!;
    Verificar(ajenoYAgotado.Resultado == ResultadoValidacionAbono.TramoIncorrecto, "prioridad: otro tramo y agotado → tramoIncorrecto (como en los tickets)");
    var ajenoYVencido = (await servicio.ValidarAsync(CobradorPublico, Escaneo(qrOctubre, SvcRadialColonia))).Abono!;
    Verificar(ajenoYVencido.Resultado == ResultadoValidacionAbono.TramoIncorrecto, "prioridad: otro tramo y vencido → tramoIncorrecto");
    var suspendidoEnVuelta = (await servicio.ValidarAsync(CobradorPublico, Escaneo(qrSuspAgotado, SvcRadialOmbues))).Abono!;
    Verificar(suspendidoEnVuelta.Resultado == ResultadoValidacionAbono.Suspendido,
        "prioridad: en el sentido contrario el par también coincide (suspendido, no tramoIncorrecto)");
    var futuroYAjeno = (await servicio.ValidarAsync(CobradorPublico, Escaneo(qrDiciembre, SvcRadialColonia))).Abono!;
    Verificar(futuroYAjeno.Resultado == ResultadoValidacionAbono.TramoIncorrecto, "prioridad: otro tramo y mes futuro → tramoIncorrecto");
    abonos.Reemplazar(qrDiciembre);
    var futuroReemplazado = (await servicio.ValidarAsync(CobradorPublico, Escaneo(qrDiciembre, SvcOmbuesRadial))).Abono!;
    Verificar(futuroReemplazado.Resultado == ResultadoValidacionAbono.Vencido, "prioridad: conjunto reemplazado de un mes futuro → vencido (no noVigente)");
    Verificar(abonos.Descuentos == 0, "prioridad: nada se descontó");
});

// ---------- vigencia por mes calendario en hora de Uruguay ----------
await Caso("mes-uruguay", async () =>
{
    var abonos = NuevoRepoAbonos();
    var reloj = new RelojPrueba(new DateTime(2026, 12, 1, 2, 30, 0, DateTimeKind.Utc)); // 23:30 del 30/11 en Montevideo
    var servicio = NuevoServicio(NuevoRepoTickets(), abonos, reloj);
    var ultimoDia = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial));
    Verificar(ultimoDia.Abono?.Resultado == ResultadoValidacionAbono.Valido,
        "mes: 23:30 del último día en Uruguay sigue vigente aunque UTC ya sea diciembre");
    var diciembre = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrDiciembre, SvcOmbuesRadial));
    Verificar(diciembre.Abono?.Resultado == ResultadoValidacionAbono.NoVigente,
        "mes: el abono de diciembre todavía no comenzó para Uruguay a esa hora (noVigente)");
    reloj.Definir(new DateTime(2026, 12, 1, 3, 30, 0, DateTimeKind.Utc)); // 00:30 del 1/12 en Montevideo
    var vencido = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono2, SvcRadialColonia));
    Verificar(vencido.Abono?.Resultado == ResultadoValidacionAbono.Vencido && abonos.Saldo(qrAbono2) == 20,
        "mes: pasada la medianoche de Uruguay el abono de noviembre vence y no se descuenta");
    var primerDia = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrDiciembre, SvcOmbuesRadial));
    Verificar(primerDia.Abono?.Resultado == ResultadoValidacionAbono.Valido && abonos.Saldo(qrDiciembre) == 19,
        "mes: el primer día del mes el abono de diciembre ya es válido");
    reloj.Definir(new DateTime(2026, 11, 1, 3, 0, 0, DateTimeKind.Utc)); // 00:00 del 1/11 en Montevideo
    var primerDiaNoviembre = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono2, SvcRadialColonia));
    Verificar(primerDiaNoviembre.Abono?.Resultado == ResultadoValidacionAbono.Valido, "mes: 00:00 del primer día en Uruguay ya es válido");
    reloj.Definir(new DateTime(2026, 11, 1, 2, 59, 0, DateTimeKind.Utc)); // 23:59 del 31/10
    var vispera = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial));
    Verificar(vispera.Abono?.Resultado == ResultadoValidacionAbono.NoVigente, "mes: 23:59 del día anterior al mes todavía no es válido (noVigente)");
});

// ---------- código inexistente, formato y mayúsculas ----------
await Caso("inexistente", async () =>
{
    var abonos = NuevoRepoAbonos();
    var servicio = NuevoServicio(NuevoRepoTickets(), abonos, new RelojPrueba(ahora));
    var antes = abonos.Saldos();
    var desconocido = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrDesconocido, SvcOmbuesRadial));
    Verificar(desconocido.Tipo == TipoCodigoValidado.Ticket && desconocido.Resultado == ResultadoValidacion.CodigoInexistente
        && desconocido.Ticket is null && desconocido.Abono is null && desconocido.UsadoUtc is null,
        "inexistente: un código que no es de ticket ni de abono → codigoInexistente (igual que antes)");
    var consultasAntes = abonos.Consultas;
    var ajeno = await servicio.ValidarAsync(CobradorPublico, Escaneo("https://example.invalid/" + new string('x', 400), SvcOmbuesRadial));
    Verificar(ajeno.Resultado == ResultadoValidacion.CodigoInexistente && abonos.Consultas == consultasAntes,
        "inexistente: un QR ajeno (formato) no consulta abonos");
    var parecido = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1.Replace('1', 'a'), SvcOmbuesRadial));
    Verificar(parecido.Resultado == ResultadoValidacion.CodigoInexistente, "inexistente: un código parecido no es un abono");
    Verificar(SinCambios(antes, abonos) && abonos.Descuentos == 0, "inexistente: ningún saldo cambió");
});

// ---------- L9: solo en los servicios asignados ----------
await Caso("L9", async () =>
{
    var abonos = NuevoRepoAbonos();
    var servicio = NuevoServicio(NuevoRepoTickets(), abonos, new RelojPrueba(ahora));
    foreach (var qr in new[] { qrAbono1, qrAgotado, qrSuspendido, qrDesconocido })
    {
        var error = await Capturar(() => servicio.ValidarAsync(CobradorPublico, Escaneo(qr, SvcSinAsignar)));
        Verificar(error is CobradorNoAsignadoException, $"L9: servicio no asignado → CobradorNoAsignadoException (código {qr[..2]}…)");
    }
    Verificar(abonos.Descuentos == 0 && abonos.Consultas == 0 && abonos.Saldo(qrAbono1) == 17,
        "L9: sin asignación no se consulta ni se descuenta ningún abono");
});

// ---------- el ticket no cambia ----------
await Caso("ticket-sin-cambios", async () =>
{
    var abonos = NuevoRepoAbonos();
    var servicio = NuevoServicio(NuevoRepoTickets(), abonos, new RelojPrueba(ahora));
    var resultado = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrTicket, SvcOmbuesRadial));
    Verificar(resultado.Tipo == TipoCodigoValidado.Ticket && resultado.Resultado == ResultadoValidacion.Valido
        && resultado.Ticket?.TicketId == "TI-1" && resultado.Ticket.OrigenNombre == "Ombúes" && resultado.UsadoUtc == ahora && resultado.Abono is null,
        "ticket: un ticket válido responde exactamente como antes (tipo ticket, resultado valido, ticket y usadoUtc, sin abono)");
    Verificar(abonos.Consultas == 0 && abonos.Descuentos == 0, "ticket: validar un ticket no consulta ni descuenta abonos");
    var repetido = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrTicket, SvcOmbuesRadial));
    Verificar(repetido.Resultado == ResultadoValidacion.YaUtilizado && repetido.UsadoUtc == ahora && repetido.Tipo == TipoCodigoValidado.Ticket,
        "ticket: el segundo escaneo sigue siendo yaUtilizado");
    var soloTickets = await new TicketsService(NuevoRepoTickets(), new RelojPrueba(ahora), parametros)
        .ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial));
    Verificar(soloTickets.Resultado == ResultadoValidacion.CodigoInexistente && soloTickets.Abono is null,
        "ticket: sin repositorio de abonos el servicio se comporta como antes (un abono sería código inexistente)");
});

// ---------- concurrencia: saldo nunca negativo, exactamente k éxitos ----------
await Caso("concurrencia", async () =>
{
    foreach (var (saldoInicial, escaneos) in new[] { (1, 8), (3, 8), (5, 5) })
    {
        var abonos = NuevoRepoAbonos();
        abonos.Agregar(qrUltima, OmbuesRadial("AB-4", saldoInicial));
        abonos.ExigirLlegadaSimultanea = escaneos;
        var servicio = NuevoServicio(NuevoRepoTickets(), abonos, new RelojPrueba(ahora));
        var resultados = await Task.WhenAll(Enumerable.Range(0, escaneos)
            .Select(_ => Task.Run(() => servicio.ValidarAsync(CobradorPublico, Escaneo(qrUltima, SvcOmbuesRadial)))));
        var validos = resultados.Where(r => r.Abono?.Resultado == ResultadoValidacionAbono.Valido).ToList();
        var esperados = Math.Min(saldoInicial, escaneos);
        Verificar(validos.Count == esperados && resultados.Count(r => r.Abono?.Resultado == ResultadoValidacionAbono.SinSaldo) == escaneos - esperados,
            $"S6: {escaneos} escaneos simultáneos con saldo {saldoInicial} → exactamente {esperados} válidos y el resto sinSaldo");
        Verificar(abonos.Saldo(qrUltima) == Math.Max(0, saldoInicial - escaneos) && abonos.SaldoMinimoObservado >= 0,
            $"S6: saldo {saldoInicial} con {escaneos} escaneos termina en {Math.Max(0, saldoInicial - escaneos)} y nunca fue negativo");
        Verificar(validos.Select(r => r.Abono!.Saldo).OrderBy(x => x).SequenceEqual(Enumerable.Range(saldoInicial - esperados, esperados)),
            $"S6: cada éxito informa su propio saldo restante, sin repetidos (saldo {saldoInicial})");
        Verificar(resultados.Where(r => r.Abono!.Resultado == ResultadoValidacionAbono.SinSaldo).All(r => r.Abono!.Saldo == 0),
            $"S6: los perdedores informan saldo 0 (saldo {saldoInicial})");
    }
    // El descuento de un abono no toca al otro del conjunto aunque se escaneen a la vez.
    var conjunto = NuevoRepoAbonos();
    conjunto.ExigirLlegadaSimultanea = 2;
    var s = NuevoServicio(NuevoRepoTickets(), conjunto, new RelojPrueba(ahora));
    await Task.WhenAll(Task.Run(() => s.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial))),
        Task.Run(() => s.ValidarAsync(CobradorPublico, Escaneo(qrAbono2, SvcRadialColonia))));
    Verificar(conjunto.Saldo(qrAbono1) == 16 && conjunto.Saldo(qrAbono2) == 19,
        "S6: dos abonos del mismo conjunto escaneados a la vez descuentan cada uno solo una unidad");
});

// ---------- carrera con una reactivación y estado imposible ----------
await Caso("carreras", async () =>
{
    var abonos = NuevoRepoAbonos();
    var servicio = NuevoServicio(NuevoRepoTickets(), abonos, new RelojPrueba(ahora));
    abonos.FallosSimuladosDelDescuento = 1; // el UPDATE no encuentra fila, pero al leer ya nada lo impide (se reactivó entre medio)
    var reintento = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial));
    Verificar(reintento.Abono?.Resultado == ResultadoValidacionAbono.Valido && abonos.Saldo(qrAbono1) == 16,
        "carrera: si el descuento falla pero ya nada lo impide, se reintenta una vez y descuenta una sola unidad");
    abonos.FallosSimuladosDelDescuento = 10;
    var imposible = await Capturar(() => servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono2, SvcRadialColonia)));
    Verificar(imposible is InvalidOperationException && abonos.Saldo(qrAbono2) == 20,
        "carrera: un estado imposible nunca se informa como éxito ni cambia el saldo");
});

// ---------- MVP-006 L18: idempotencia de la validación (idValidacion) ----------
const string IdA = "3f2b8c1e-5a4d-4e6f-9b7a-1c2d3e4f5a6b";
const string IdB = "a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d";
const string CobradorPublico2 = "cobrador-publico-2";

// L18 / MySQL: la transacción idempotente debe leer lo último confirmado. Con REPEATABLE READ (InnoDB por defecto) un UPDATE
// condicional sin filas seguido de una lectura de la misma transacción ve una instantánea vieja: el escaneo concurrente que
// perdió la última unidad no encontraba motivo de rechazo y terminaba en InvalidOperationException (hallado en MySqlAbonos).
await Caso("idem-aislamiento", async () =>
{
    Verificar(ValidacionesProcesadasRepository.NivelDeAislamiento == System.Data.IsolationLevel.ReadCommitted,
        "L18: la transacción idempotente usa READ COMMITTED (cada lectura ve lo último confirmado, no una instantánea vieja)");
    await Task.CompletedTask;
});

await Caso("idem-repetido", async () =>
{
    var abonos = NuevoRepoAbonos();
    var procesadas = new FakeValidacionesProcesadasRepository();
    var servicio = NuevoServicio(NuevoRepoTickets(), abonos, new RelojPrueba(ahora), procesadas);
    var primero = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial, IdA));
    Verificar(primero.Abono?.Resultado == ResultadoValidacionAbono.Valido && primero.Abono.Saldo == 16 && abonos.Saldo(qrAbono1) == 16,
        "L18: el primer procesamiento con idValidacion descuenta una unidad como siempre (17 → 16)");
    var repetido = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial, IdA));
    Verificar(Cuerpo(repetido) == Cuerpo(primero), "L18: repetir el mismo idValidacion devuelve exactamente el mismo cuerpo");
    Verificar(abonos.Saldo(qrAbono1) == 16 && abonos.Descuentos == 1, "L18: repetir el mismo idValidacion no descuenta una segunda unidad");
    var tercero = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial, IdA.ToUpperInvariant()));
    Verificar(Cuerpo(tercero) == Cuerpo(primero) && abonos.Descuentos == 1, "L18: el UUID en mayúsculas es la misma clave");
    var otroEscaneo = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial, IdB));
    Verificar(otroEscaneo.Abono?.Resultado == ResultadoValidacionAbono.Valido && otroEscaneo.Abono.Saldo == 15 && abonos.Saldo(qrAbono1) == 15,
        "L18: otro idValidacion es otro escaneo y descuenta (16 → 15)");
    var reintentoViejo = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial, IdA));
    Verificar(Cuerpo(reintentoViejo) == Cuerpo(primero) && abonos.Saldo(qrAbono1) == 15,
        "L18: reintentar el primero después de otro escaneo sigue devolviendo la respuesta guardada");

    // Un rechazo también se guarda: el reintento ve el mismo rechazo aunque el estado haya cambiado.
    const string IdRechazo = "0d0d0d0d-0000-4000-8000-000000000001";
    var agotado = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAgotado, SvcOmbuesRadial, IdRechazo));
    abonos.Agregar(qrAgotado, OmbuesRadial("AB-3", 5));
    var agotadoRepetido = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAgotado, SvcOmbuesRadial, IdRechazo));
    Verificar(agotado.Abono?.Resultado == ResultadoValidacionAbono.SinSaldo && Cuerpo(agotadoRepetido) == Cuerpo(agotado) && abonos.Saldo(qrAgotado) == 5,
        "L18: un rechazo también queda guardado y se repite igual sin descontar");
});

await Caso("idem-ticket", async () =>
{
    var abonos = NuevoRepoAbonos();
    var procesadas = new FakeValidacionesProcesadasRepository();
    var servicio = NuevoServicio(NuevoRepoTickets(), abonos, new RelojPrueba(ahora), procesadas);
    var primero = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrTicket, SvcOmbuesRadial, IdA));
    Verificar(primero.Tipo == TipoCodigoValidado.Ticket && primero.Resultado == ResultadoValidacion.Valido && primero.Ticket?.TicketId == "TI-1" && primero.UsadoUtc == ahora,
        "L18: un ticket con idValidacion responde igual que sin él en el primer escaneo");
    var repetido = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrTicket, SvcOmbuesRadial, IdA));
    Verificar(repetido.Resultado == ResultadoValidacion.Valido && Cuerpo(repetido) == Cuerpo(primero),
        "L18: reintentar el ticket con el mismo idValidacion devuelve «valido» (no yaUtilizado) con el mismo cuerpo");
    var sinId = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrTicket, SvcOmbuesRadial));
    Verificar(sinId.Resultado == ResultadoValidacion.YaUtilizado, "L18: un escaneo nuevo sin idValidacion del mismo ticket es yaUtilizado");
    var otraClave = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrTicket, SvcOmbuesRadial, IdB));
    Verificar(otraClave.Resultado == ResultadoValidacion.YaUtilizado, "L18: otra clave sobre el ticket ya consumido es yaUtilizado");
    var inexistente = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrDesconocido, SvcOmbuesRadial, "0d0d0d0d-0000-4000-8000-000000000002"));
    Verificar(inexistente.Resultado == ResultadoValidacion.CodigoInexistente && procesadas.Registros == 3, "L18: también se guarda codigoInexistente");
});

await Caso("idem-otro-cobrador", async () =>
{
    var abonos = NuevoRepoAbonos();
    var tickets = NuevoRepoTickets();
    tickets.Cobradores[CobradorPublico2] = "US-10";
    tickets.Asignar("US-10", SvcOmbuesRadial);
    var procesadas = new FakeValidacionesProcesadasRepository();
    var servicio = NuevoServicio(tickets, abonos, new RelojPrueba(ahora), procesadas);
    var primero = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial, IdA));
    var error = await Capturar(() => servicio.ValidarAsync(CobradorPublico2, Escaneo(qrAbono1, SvcOmbuesRadial, IdA)));
    Verificar(error is ValidacionDeOtroCobradorException, "L18: el mismo idValidacion de otro cobrador → ValidacionDeOtroCobradorException");
    Verificar(abonos.Saldo(qrAbono1) == 16 && abonos.Descuentos == 1, "L18: el otro cobrador no descuenta ni cambia nada");
    var propio = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial, IdA));
    Verificar(Cuerpo(propio) == Cuerpo(primero), "L18: el cobrador original sigue recibiendo la respuesta guardada");
});

await Caso("idem-formato", async () =>
{
    var abonos = NuevoRepoAbonos();
    var procesadas = new FakeValidacionesProcesadasRepository();
    var servicio = NuevoServicio(NuevoRepoTickets(), abonos, new RelojPrueba(ahora), procesadas);
    foreach (var malo in new[] { "abc", "", "  ", "{" + IdA + "}", IdA.Replace("-", ""), IdA + "x", "3f2b8c1e-5a4d-4e6f-9b7a-1c2d3e4f5a6z" })
    {
        var error = await Capturar(() => servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial, malo)));
        Verificar(error is IdValidacionInvalidaException && error is ArgumentException, $"L18: idValidacion mal formado «{malo}» → IdValidacionInvalidaException");
    }
    Verificar(abonos.Saldo(qrAbono1) == 17 && abonos.Descuentos == 0 && procesadas.Registros == 0, "L18: un idValidacion inválido no descuenta ni guarda nada");
    var nulo = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial, null));
    Verificar(nulo.Abono?.Resultado == ResultadoValidacionAbono.Valido, "L18: sin idValidacion (nulo) es válido");
});

await Caso("idem-sin-id", async () =>
{
    var abonos = NuevoRepoAbonos();
    var procesadas = new FakeValidacionesProcesadasRepository();
    var servicio = NuevoServicio(NuevoRepoTickets(), abonos, new RelojPrueba(ahora), procesadas);
    var a = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial));
    var b = await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial));
    Verificar(a.Abono?.Saldo == 16 && b.Abono?.Saldo == 15 && abonos.Saldo(qrAbono1) == 15, "L18: sin idValidacion cada escaneo descuenta, como antes");
    Verificar(procesadas.Registros == 0 && procesadas.Ejecuciones == 0, "L18: sin idValidacion no se guarda ningún registro");
    var sinRepo = await new TicketsService(NuevoRepoTickets(), new RelojPrueba(ahora), parametros, abonos)
        .ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial, IdA));
    Verificar(sinRepo.Abono?.Saldo == 14, "L18: sin repositorio de idempotencia el servicio se comporta como antes aun con idValidacion");
});

await Caso("idem-concurrente", async () =>
{
    var abonos = NuevoRepoAbonos();
    var procesadas = new FakeValidacionesProcesadasRepository();
    var servicio = NuevoServicio(NuevoRepoTickets(), abonos, new RelojPrueba(ahora), procesadas);
    var inicio = new TaskCompletionSource();
    var mismas = Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
    {
        await inicio.Task;
        return await servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial, IdA));
    })).ToList();
    inicio.SetResult();
    var resultados = await Task.WhenAll(mismas);
    Verificar(abonos.Descuentos == 1 && abonos.Saldo(qrAbono1) == 16, "L18: ocho solicitudes simultáneas con el mismo idValidacion → exactamente un descuento");
    Verificar(resultados.Select(Cuerpo).Distinct().Count() == 1 && resultados[0].Abono?.Saldo == 16, "L18: las ocho reciben exactamente la misma respuesta");
    Verificar(procesadas.Registros == 1, "L18: queda un único registro de la clave");

    var distintas = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() =>
        servicio.ValidarAsync(CobradorPublico, Escaneo(qrAbono2, SvcRadialColonia, Guid.NewGuid().ToString("D"))))));
    Verificar(distintas.Count(r => r.Abono?.Resultado == ResultadoValidacionAbono.Valido) == 5 && abonos.Saldo(qrAbono2) == 15,
        "L18: cinco claves distintas simultáneas son cinco escaneos y descuentan cinco unidades");

    // Si el procesamiento falla, la transacción no guarda nada y la clave se puede reintentar.
    var otro = NuevoRepoAbonos();
    var procesadas2 = new FakeValidacionesProcesadasRepository();
    var s2 = NuevoServicio(NuevoRepoTickets(), otro, new RelojPrueba(ahora), procesadas2);
    otro.FallosSimuladosDelDescuento = 10;
    var fallo = await Capturar(() => s2.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial, IdA)));
    Verificar(fallo is InvalidOperationException && procesadas2.Registros == 0 && otro.Saldo(qrAbono1) == 17,
        "L18: un fallo en el procesamiento no deja registro (la clave no queda consumida)");
    otro.FallosSimuladosDelDescuento = 0;
    var reintento = await s2.ValidarAsync(CobradorPublico, Escaneo(qrAbono1, SvcOmbuesRadial, IdA));
    Verificar(reintento.Abono?.Resultado == ResultadoValidacionAbono.Valido && otro.Saldo(qrAbono1) == 16 && procesadas2.Registros == 1,
        "L18: tras el fallo, reintentar la misma clave procesa y descuenta una sola unidad");
});

// ---------- HTTP real: 401/403 y contratos JSON ----------
await Caso("http", async () =>
{
    var configuracion = new Dictionary<string, string?>
    {
        ["Jwt:Key"] = "clave-sintetica-solo-pruebas-0123456789-abcdef", ["Jwt:Issuer"] = "berruti-api-prueba", ["Jwt:Audience"] = "berruti-clientes-prueba",
        ["ConnectionStrings:Berruti"] = "Server=localhost;Database=berrutilocal;User ID=berruti_app;Password=ficticia-no-conexion"
    };
    var abonos = NuevoRepoAbonos();
    var tickets = NuevoRepoTickets();
    tickets.Cobradores[CobradorPublico2] = "US-10";
    tickets.Asignar("US-10", SvcOmbuesRadial);
    tickets.Asignar("US-10", SvcRadialColonia);
    var procesadasHttp = new FakeValidacionesProcesadasRepository();
    var builder = WebApplication.CreateBuilder();
    builder.WebHost.UseUrls("http://127.0.0.1:0");
    builder.Logging.ClearProviders();
    builder.Configuration.AddInMemoryCollection(configuracion);
    builder.Services.AgregarAutenticacionLocal(builder.Configuration, builder.Environment);
    builder.Services.AddSingleton<API_Berruti.Repositories.Authentication.IVersionesCredencialRepository>(new VersionesSinCambios());
    builder.Services.AddControllers().AddApplicationPart(typeof(ValidacionesTicketController).Assembly)
        .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false)));
    builder.Services.AddSingleton<TimeProvider>(new RelojPrueba(ahora));
    builder.Services.AddSingleton(parametros);
    builder.Services.AddSingleton<ITicketsRepository>(tickets);
    builder.Services.AddSingleton<IAbonosValidacionRepository>(abonos);
    builder.Services.AddSingleton<IValidacionesProcesadasRepository>(procesadasHttp);
    builder.Services.AddScoped<ITicketsService, TicketsService>();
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
        async Task<(HttpStatusCode Estado, string Texto)> Post(string? token, object cuerpo)
        {
            using var pedido = new HttpRequestMessage(HttpMethod.Post, "/api/validaciones-ticket") { Content = JsonContent.Create(cuerpo) };
            if (token is not null) pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var respuesta = await http.SendAsync(pedido);
            return (respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync());
        }
        var cobrador = Token(CobradorPublico, RolIngreso.Cobrador);
        var cuerpoAbono = new { qrOpaco = qrAbono1, servicioId = SvcOmbuesRadial };

        Verificar((await Post(null, cuerpoAbono)).Estado == HttpStatusCode.Unauthorized, "HTTP: validar un abono sin identidad → 401");
        Verificar((await Post(Token("pasajero-publico-1", RolIngreso.Pasajero), cuerpoAbono)).Estado == HttpStatusCode.Forbidden, "HTTP: un pasajero no valida abonos → 403");
        Verificar((await Post(Token("admin-publico", RolIngreso.Administrador), cuerpoAbono)).Estado == HttpStatusCode.Forbidden, "HTTP: un administrador no valida abonos → 403");
        Verificar(abonos.Descuentos == 0 && abonos.Saldo(qrAbono1) == 17, "HTTP: los 401/403 no descuentan");
        Verificar((await Post(cobrador, new { qrOpaco = "  ", servicioId = SvcOmbuesRadial })).Estado == HttpStatusCode.BadRequest, "HTTP: código vacío → 400");

        var valido = await Post(cobrador, cuerpoAbono);
        using (var json = JsonDocument.Parse(valido.Texto))
        {
            var raiz = json.RootElement;
            var abono = raiz.GetProperty("abono");
            Verificar(valido.Estado == HttpStatusCode.OK && raiz.GetProperty("tipo").GetString() == "abono"
                && abono.GetProperty("resultado").GetString() == "valido" && abono.GetProperty("saldo").GetInt32() == 16
                && abono.GetProperty("iniciales").GetInt32() == 20 && abono.GetProperty("origenNombre").GetString() == "Ombúes"
                && abono.GetProperty("vigenteHasta").GetString() == "2026-11-30",
                "HTTP: abono válido → 200 con tipo `abono`, `abono.resultado` `valido`, saldo 16 e iniciales 20 (JSON camelCase)");
            Verificar(raiz.GetProperty("resultado").ValueKind == JsonValueKind.Null && raiz.GetProperty("ticket").ValueKind == JsonValueKind.Null,
                "HTTP: con un abono `resultado` y `ticket` van en null");
        }
        Verificar(!valido.Texto.Contains(qrAbono1) && !valido.Texto.Contains("US-") && !valido.Texto.Contains("pasajero"),
            "HTTP: la respuesta no devuelve el QR ni datos del pasajero ni IDs internos de usuario");
        foreach (var (qr, servicioId, esperado) in new[]
        {
            (qrAgotado, SvcOmbuesRadial, "sinSaldo"), (qrOctubre, SvcOmbuesRadial, "vencido"), (qrDiciembre, SvcOmbuesRadial, "noVigente"), (qrSuspendido, SvcOmbuesRadial, "suspendido"),
            (qrAbono1, SvcRadialColonia, "tramoIncorrecto")
        })
        {
            var respuesta = await Post(cobrador, new { qrOpaco = qr, servicioId });
            using var json = JsonDocument.Parse(respuesta.Texto);
            Verificar(respuesta.Estado == HttpStatusCode.OK && json.RootElement.GetProperty("abono").GetProperty("resultado").GetString() == esperado,
                $"HTTP: abono → `abono.resultado` `{esperado}`");
        }
        Verificar(abonos.Saldo(qrAgotado) == 0 && abonos.Saldo(qrSuspendido) == 10 && abonos.Saldo(qrAbono1) == 16,
            "HTTP: los rechazos no cambiaron saldos (solo el válido descontó)");
        var sinAsignar = await Post(cobrador, new { qrOpaco = qrAbono2, servicioId = SvcSinAsignar });
        Verificar(sinAsignar.Estado == HttpStatusCode.Forbidden && sinAsignar.Texto.Length == 0 && abonos.Saldo(qrAbono2) == 20,
            "HTTP: abono en un servicio no asignado → 403 sin cuerpo y sin descuento");

        var ticket = await Post(cobrador, new { qrOpaco = qrTicket, servicioId = SvcOmbuesRadial });
        using (var json = JsonDocument.Parse(ticket.Texto))
        {
            var raiz = json.RootElement;
            Verificar(ticket.Estado == HttpStatusCode.OK && raiz.GetProperty("resultado").GetString() == "valido" && raiz.GetProperty("tipo").GetString() == "ticket"
                && raiz.GetProperty("ticket").GetProperty("origenNombre").GetString() == "Ombúes" && raiz.GetProperty("usadoUtc").GetDateTime() == ahora,
                "HTTP: un ticket conserva `resultado`, `ticket` y `usadoUtc` y suma `tipo` `ticket`");
            Verificar(raiz.GetProperty("abono").ValueKind == JsonValueKind.Null, "HTTP: con un ticket `abono` va en null");
        }
        // L18: idValidacion por HTTP.
        var cobrador2 = Token(CobradorPublico2, RolIngreso.Cobrador);
        var saldoAntes = abonos.Saldo(qrAbono2);
        var conId = new { qrOpaco = qrAbono2, servicioId = SvcRadialColonia, idValidacion = IdA };
        var idPrimero = await Post(cobrador, conId);
        var idRepetido = await Post(cobrador, conId);
        Verificar(idPrimero.Estado == HttpStatusCode.OK && idRepetido.Estado == HttpStatusCode.OK && idRepetido.Texto == idPrimero.Texto,
            "HTTP L18: repetir el mismo idValidacion → 200 con exactamente el mismo cuerpo");
        Verificar(abonos.Saldo(qrAbono2) == saldoAntes - 1, "HTTP L18: el reintento no descontó una segunda unidad");
        var otroCobrador = await Post(cobrador2, new { qrOpaco = qrAbono2, servicioId = SvcRadialColonia, idValidacion = IdA });
        Verificar(otroCobrador.Estado == HttpStatusCode.Conflict && abonos.Saldo(qrAbono2) == saldoAntes - 1,
            "HTTP L18: el mismo idValidacion de otro cobrador → 409 sin cambios");
        foreach (var malo in new[] { "no-es-uuid", "", "12345678123456781234567812345678" })
        {
            var invalido = await Post(cobrador, new { qrOpaco = qrAbono2, servicioId = SvcRadialColonia, idValidacion = malo });
            Verificar(invalido.Estado == HttpStatusCode.BadRequest && abonos.Saldo(qrAbono2) == saldoAntes - 1,
                $"HTTP L18: idValidacion «{malo}» mal formado → 400 sin cambios");
        }
        var sinIdHttp = await Post(cobrador, new { qrOpaco = qrAbono2, servicioId = SvcRadialColonia });
        Verificar(sinIdHttp.Estado == HttpStatusCode.OK && abonos.Saldo(qrAbono2) == saldoAntes - 2, "HTTP L18: sin idValidacion el comportamiento no cambia");

        var inexistente = await Post(cobrador, new { qrOpaco = qrDesconocido, servicioId = SvcOmbuesRadial });
        using (var json = JsonDocument.Parse(inexistente.Texto))
            Verificar(json.RootElement.GetProperty("resultado").GetString() == "codigoInexistente" && json.RootElement.GetProperty("tipo").GetString() == "ticket",
                "HTTP: un código inexistente sigue siendo `codigoInexistente`");
    }
    finally { await app.StopAsync(); }
});

// ---------- SQL generado por EF y contratos estáticos ----------
await Caso("sql", () =>
{
    using var contexto = new API_Berruti.Data.BerrutiDbContext(new DbContextOptionsBuilder<API_Berruti.Data.BerrutiDbContext>()
        .UseMySQL("server=localhost;port=3306;database=berrutilocal;user=berruti_app;password=sin-conexion").Options);
    var sql = AbonosValidacionRepository.ConsultaPorQr(contexto, "ABC").ToQueryString();
    Verificar(sql.Contains("`abono`") && sql.Contains("`asignacion_abonos`") && sql.Contains("`parada`") && sql.Contains("`qr_opaco` = 'ABC'")
        && sql.Contains("`saldo`") && sql.Contains("`suspendida`") && sql.Contains("`vigente_hasta`"),
        "SQL: la consulta por QR une abono, conjunto y paradas");
    var tipoIdem = contexto.Model.FindEntityType(typeof(ValidacionProcesadaRegistro));
    Verificar(tipoIdem?.GetTableName() == "validacion_procesada" && tipoIdem.FindPrimaryKey()!.Properties.Single().GetColumnName() == "id_validacion"
        && tipoIdem.GetForeignKeys().Any(k => k.PrincipalEntityType.GetTableName() == "usuario"),
        "L18: validacion_procesada tiene clave primaria id_validacion y FK al cobrador");
    return Task.CompletedTask;
});

await Caso("contratos", () =>
{
    Verificar(Enum.GetNames<ResultadoValidacionAbono>().OrderBy(n => n).SequenceEqual(["NoVigente", "SinSaldo", "Suspendido", "TramoIncorrecto", "Valido", "Vencido"]),
        "contrato: seis resultados de abono (valido, sinSaldo, vencido, noVigente, suspendido, tramoIncorrecto)");
    Verificar(Enum.GetNames<ResultadoValidacion>().Length == 6, "contrato: los resultados de ticket son seis (FIN-013 suma anuladoPorDevolucion)");
    Verificar(Enum.GetNames<TipoCodigoValidado>().OrderBy(n => n).SequenceEqual(["Abono", "Ticket"]), "contrato: tipo ticket | abono");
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

// Emula la sentencia SQL real: la decisión y el descuento ocurren juntos, indivisibles respecto de otros descuentos.
sealed class FakeAbonosValidacionRepository : IAbonosValidacionRepository
{
    private readonly object _gate = new();
    private int _llegadas;
    private readonly TaskCompletionSource _todos = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Dictionary<string, AbonoRegistroValidacion> _abonos = new(StringComparer.Ordinal);
    public Dictionary<string, ParDeTramo> Servicios { get; } = new(StringComparer.Ordinal);
    public int Descuentos { get; private set; }
    public int Consultas { get; private set; }
    public int SaldoMinimoObservado { get; private set; } = int.MaxValue;
    public int FallosSimuladosDelDescuento { get; set; }
    // Con N > 0, ningún descuento decide hasta que lleguen N simultáneos.
    public int ExigirLlegadaSimultanea { get; set; }

    public void Agregar(string qr, AbonoRegistroValidacion abono) { lock (_gate) _abonos[qr] = abono; }
    public int Saldo(string qr) { lock (_gate) return _abonos[qr].Saldo; }
    public List<(string Qr, int Saldo)> Saldos() { lock (_gate) return _abonos.Select(x => (x.Key, x.Value.Saldo)).ToList(); }
    public void Reemplazar(string qr) { lock (_gate) _abonos[qr] = _abonos[qr] with { Vigente = false }; }

    public Task<ParDeTramo?> BuscarParDelServicioAsync(string servicioId, CancellationToken cancellationToken = default)
    {
        lock (_gate) return Task.FromResult(Servicios.TryGetValue(servicioId, out var par) ? par : null);
    }

    public async Task<AbonoRegistroValidacion?> DescontarAsync(string qrOpaco, ParDeTramo tramo, DateTime hoyLocal, CancellationToken cancellationToken = default)
    {
        if (ExigirLlegadaSimultanea > 0)
        {
            if (Interlocked.Increment(ref _llegadas) == ExigirLlegadaSimultanea) _todos.SetResult();
            await _todos.Task;
        }
        lock (_gate)
        {
            if (FallosSimuladosDelDescuento > 0) { FallosSimuladosDelDescuento--; return null; }
            if (!_abonos.TryGetValue(qrOpaco, out var a)) return null;
            var mismoPar = (a.ExtremoAId == tramo.OrigenId && a.ExtremoBId == tramo.DestinoId) || (a.ExtremoAId == tramo.DestinoId && a.ExtremoBId == tramo.OrigenId);
            if (a.Saldo <= 0 || !a.Vigente || a.Suspendida || hoyLocal.Date < a.VigenteDesde.Date || hoyLocal.Date > a.VigenteHasta.Date || !mismoPar) return null;
            a = a with { Saldo = a.Saldo - 1 };
            _abonos[qrOpaco] = a;
            Descuentos++;
            SaldoMinimoObservado = Math.Min(SaldoMinimoObservado, a.Saldo);
            return a;
        }
    }

    public Task<AbonoRegistroValidacion?> BuscarPorQrAsync(string qrOpaco, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Consultas++;
            return Task.FromResult(_abonos.TryGetValue(qrOpaco, out var a) ? a : null);
        }
    }
}

// Emula la transacción real: la clave es la clave primaria, así que dos solicitudes con la misma clave se serializan; el
// efecto y el registro se confirman juntos y, si el efecto falla, no queda registro.
sealed class FakeValidacionesProcesadasRepository : IValidacionesProcesadasRepository
{
    private readonly object _gate = new();
    private readonly Dictionary<string, (string Cobrador, string Json)> _filas = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SemaphoreSlim> _claves = new(StringComparer.Ordinal);
    public int Ejecuciones { get; private set; }
    public int Registros { get { lock (_gate) return _filas.Count; } }

    public async Task<ValidacionProcesada> EjecutarAsync(string idValidacion, string cobradorId, DateTime ahoraUtc,
        Func<CancellationToken, Task<string>> procesar, CancellationToken cancellationToken = default)
    {
        SemaphoreSlim clave;
        lock (_gate)
        {
            if (!_claves.TryGetValue(idValidacion, out clave!)) _claves[idValidacion] = clave = new SemaphoreSlim(1, 1);
        }
        await clave.WaitAsync(cancellationToken);
        try
        {
            lock (_gate)
                if (_filas.TryGetValue(idValidacion, out var fila)) return new ValidacionProcesada(true, fila.Cobrador, fila.Json);
            await Task.Yield();
            var json = await procesar(cancellationToken);
            lock (_gate)
            {
                _filas[idValidacion] = (cobradorId, json);
                Ejecuciones++;
            }
            return new ValidacionProcesada(false, cobradorId, json);
        }
        finally { clave.Release(); }
    }
}

sealed class EstadoFake
{
    public required TicketRegistro Datos { get; init; }
    public DateTime? UsadoUtc { get; set; }
}

sealed class FakeTicketsRepository : ITicketsRepository
{
    private readonly object _gate = new();
    public Dictionary<string, EstadoFake> Tickets { get; } = new(StringComparer.Ordinal);
    public HashSet<(string Cobrador, string Servicio)> Asignaciones { get; } = [];
    public string? CobradorId { get; set; }
    // Cobradores adicionales por identificador público (si no está, se usa CobradorId).
    public Dictionary<string, string> Cobradores { get; } = new(StringComparer.Ordinal);
    public void Asignar(string cobradorId, string servicioId) => Asignaciones.Add((cobradorId, servicioId));
    public FakeTicketsRepository ConAsignacion(string cobradorId, string servicioId) { Asignar(cobradorId, servicioId); return this; }
    public void Agregar(TicketRegistro datos) => Tickets[datos.QrOpaco] = new EstadoFake { Datos = datos };

    public Task<IReadOnlyList<TicketRegistro>> ListarDePasajeroAsync(string identificadorPublico, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TicketRegistro>>([]);

    public Task<string> BuscarCobradorIdAsync(string identificadorPublico, CancellationToken cancellationToken = default) =>
        Cobradores.TryGetValue(identificadorPublico, out var otro) ? Task.FromResult(otro)
            : CobradorId is null ? Task.FromException<string>(new UnauthorizedAccessException()) : Task.FromResult(CobradorId);

    public Task<bool> EstaAsignadoAsync(string cobradorId, string servicioId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Asignaciones.Contains((cobradorId, servicioId)));

    public Task<bool> ConsumirAsync(string qrOpaco, string servicioId, string cobradorId, DateTime ahoraUtc, DateTime inicioDiaLocal, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!Tickets.TryGetValue(qrOpaco, out var e)) return Task.FromResult(false);
            if (e.UsadoUtc is not null || e.Datos.ServicioId != servicioId || e.Datos.Salida < inicioDiaLocal) return Task.FromResult(false);
            e.UsadoUtc = ahoraUtc;
            return Task.FromResult(true);
        }
    }

    public Task<TicketRegistro?> BuscarPorQrAsync(string qrOpaco, CancellationToken cancellationToken = default)
    {
        lock (_gate) return Task.FromResult(Tickets.TryGetValue(qrOpaco, out var e) ? e.Datos with { UsadoUtc = e.UsadoUtc } : null);
    }
}

// FIN-044: la autenticación consulta la versión de credencial; estas cuentas ficticias nunca restablecieron su contraseña.
sealed class VersionesSinCambios : API_Berruti.Repositories.Authentication.IVersionesCredencialRepository
{
    public Task<int?> ConsultarAsync(string identificadorPublico, CancellationToken cancellationToken) => Task.FromResult<int?>(0);
}
