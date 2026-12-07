using System.Text.Json;
using Web_App.Models.Assistant;
using Web_App.Models.Authentication;
using Web_App.Models.Operational;
using Web_App.Services.Assistant;
using Web_App.Services.Authentication;

var total = 0;
var passed = 0;

void Verificar(bool condicion, string nombre)
{
    total++;
    if (condicion) { passed++; Console.WriteLine($"PASS {nombre}"); }
    else Console.WriteLine($"FAIL {nombre}");
}

async Task Caso(string nombre, Func<Task> prueba)
{
    try { await prueba(); }
    catch (Exception e) { total++; Console.WriteLine($"FAIL {nombre}: {e.GetType().Name} {e.Message}"); }
}

static RespuestaApiAdministracion R(bool ok, int? st, string? body, string msg, string? motivo = null) => new(ok, st, body, msg, motivo);
static string Cuerpo(Guid id, string texto) => JsonSerializer.Serialize(new
{
    conversacionId = id,
    respuesta = texto,
    sugerencias = new[]
    {
        new { origenId = "P-1", origenNombre = "Carmelo", destinoId = "P-2", destinoNombre = "Mercedes", fecha = "2026-12-08",
              salida = "2026-12-08T08:00:00", llegada = "2026-12-08T09:30:00", precioTotal = 250.5m, precioEstimado = true, conTransbordo = false }
    }
});

await Caso("200 mapea respuesta y sugerencias", async () =>
{
    var s = new FakeSession(R(true, 200, "", "ok"));
    var cli = new AsistenteCliente(s);
    s.Responses.Clear(); s.Responses.Enqueue(R(true, 200, Cuerpo(cli.ConversacionId, "Hay una salida a las 08:00."), "ok"));
    var r = await cli.EnviarAsync("  ¿Cómo llego a Mercedes mañana a las 8?  ");
    Verificar(r.Tipo == TipoResultadoAsistente.Exito && r.Datos is { Sugerencias.Count: 1 }, "200: exito con una sugerencia");
    var sg = r.Datos!.Sugerencias[0];
    Verificar(sg.OrigenId == "P-1" && sg.DestinoNombre == "Mercedes" && sg.Fecha == new DateOnly(2026, 12, 8)
        && sg.Salida == new DateTime(2026, 12, 8, 8, 0, 0) && sg.PrecioTotal == 250.5m && sg.PrecioEstimado && !sg.ConTransbordo, "200: campos de la sugerencia");
    Verificar(cli.Mensajes.Count == 2 && cli.Mensajes[0].Rol == "pasajero" && cli.Mensajes[1].Rol == "asistente"
        && cli.Mensajes[1].Texto == "Hay una salida a las 08:00." && cli.Mensajes[1].Sugerencias.Count == 1, "200: pregunta y respuesta conservadas");
    Verificar(s.Calls.Count == 1 && s.Calls[0].Metodo == HttpMethod.Post && s.Calls[0].Ruta == "api/asistente/enviar", "200: POST api/asistente/enviar");
    Verificar(s.Esperas.Count == 1 && s.Esperas[0] == TimeSpan.FromSeconds(45), "L10: el chat espera hasta 45 s (más que los 40 s de la API)");
    using var doc = JsonDocument.Parse(s.Calls[0].Json!);
    Verificar(doc.RootElement.GetProperty("conversacionId").GetGuid() == cli.ConversacionId
        && doc.RootElement.GetProperty("pregunta").GetString() == "¿Cómo llego a Mercedes mañana a las 8?", "200: cuerpo con ConversacionId y pregunta recortada");
});

await Caso("conversacion se conserva entre llamadas", async () =>
{
    var s = new FakeSession();
    var cli = new AsistenteCliente(s);
    var id = cli.ConversacionId;
    s.Responses.Enqueue(R(true, 200, Cuerpo(id, "uno"), "ok"));
    s.Responses.Enqueue(R(true, 200, Cuerpo(id, "dos"), "ok"));
    await cli.EnviarAsync("primera");
    await cli.EnviarAsync("segunda");
    using var d1 = JsonDocument.Parse(s.Calls[0].Json!);
    using var d2 = JsonDocument.Parse(s.Calls[1].Json!);
    Verificar(id != Guid.Empty && d1.RootElement.GetProperty("conversacionId").GetGuid() == id && d2.RootElement.GetProperty("conversacionId").GetGuid() == id && cli.ConversacionId == id,
        "mismo ConversacionId en dos envios");
    Verificar(cli.Mensajes.Count == 4, "cuatro mensajes acumulados");
});

await Caso("NuevoChat", async () =>
{
    var s = new FakeSession();
    var cli = new AsistenteCliente(s);
    var id = cli.ConversacionId;
    s.Responses.Enqueue(R(true, 200, Cuerpo(id, "uno"), "ok"));
    await cli.EnviarAsync("hola");
    cli.NuevoChat();
    Verificar(cli.ConversacionId != id && cli.ConversacionId != Guid.Empty && cli.Mensajes.Count == 0, "NuevoChat cambia id y vacia mensajes");
});

await Caso("errores tipados sin texto interno", async () =>
{
    var casos = new (RespuestaApiAdministracion Resp, TipoResultadoAsistente Esperado, string Nombre)[]
    {
        (R(false, 400, null, "La API no pudo completar la operación.", "Detalle interno del modelo openrouter 429"), TipoResultadoAsistente.Invalida, "400"),
        (R(false, 401, null, "La sesión venció o no es válida. Ingresá nuevamente."), TipoResultadoAsistente.SesionVencida, "401"),
        (R(false, 404, null, "La API no pudo completar la operación."), TipoResultadoAsistente.NoEncontrada, "404"),
        (R(false, 502, null, "La API no pudo completar la operación.", "OpenRouter:ApiKey missing"), TipoResultadoAsistente.NoDisponible, "502"),
        (R(false, null, null, "La solicitud agotó el tiempo de espera. Reintentá."), TipoResultadoAsistente.NoDisponible, "timeout"),
        (R(false, null, null, "No se pudo contactar con la API. Revisá la conexión y reintentá."), TipoResultadoAsistente.NoDisponible, "red"),
        (R(true, 200, "{no es json", "ok"), TipoResultadoAsistente.NoDisponible, "200 con JSON invalido"),
        (R(true, 200, "", "ok"), TipoResultadoAsistente.NoDisponible, "200 vacio"),
    };
    foreach (var (resp, esperado, nombre) in casos)
    {
        var s = new FakeSession(resp);
        var cli = new AsistenteCliente(s);
        var r = await cli.EnviarAsync("pregunta valida");
        var mensaje = r.Mensaje ?? "";
        Verificar(r.Tipo == esperado && r.Datos is null, $"{nombre}: tipo {esperado}");
        Verificar(!mensaje.Contains("OpenRouter", StringComparison.OrdinalIgnoreCase) && !mensaje.Contains("429") && !mensaje.Contains("Detalle interno")
            && !mensaje.Contains("ApiKey") && !mensaje.Contains("La API no pudo") && !mensaje.Contains("Exception"), $"{nombre}: mensaje sin detalles internos");
        Verificar(cli.Mensajes.Count == 0, $"{nombre}: no se guardan mensajes");
    }
    var nd = await new AsistenteCliente(new FakeSession(R(false, 502, null, "x"))).EnviarAsync("hola");
    Verificar(nd.Mensaje == AsistenteCliente.MensajeNoDisponible
        && AsistenteCliente.MensajeNoDisponible == "El asistente no está disponible en este momento. Probá más tarde o usá Buscar itinerario.", "502: mensaje claro en español");
    var venc = await new AsistenteCliente(new FakeSession(R(false, 401, null, "x"))).EnviarAsync("hola");
    Verificar(venc.Mensaje == "Tu sesión venció, ingresá de nuevo.", "401: mensaje de sesión vencida");
});

await Caso("sesion no autenticada", async () =>
{
    var s = new FakeSession { Autenticada = false };
    var r = await new AsistenteCliente(s).EnviarAsync("hola");
    Verificar(r.Tipo == TipoResultadoAsistente.SesionVencida && s.Calls.Count == 0, "sin sesion: SesionVencida sin llamar a la API");
});

await Caso("validacion de la pregunta", async () =>
{
    foreach (var (texto, valida) in new (string?, bool)[]
    {
        (null, false), ("", false), ("   ", false), ("a", false), (" a ", false), ("ab", true), ("  ab  ", true),
        (new string('x', 1000), true), (new string('x', 1001), false), ("  " + new string('x', 1000) + "  ", true),
    })
    {
        var s = new FakeSession();
        if (valida) s.Responses.Enqueue(R(true, 200, Cuerpo(Guid.NewGuid(), "ok"), "ok"));
        var r = await new AsistenteCliente(s).EnviarAsync(texto);
        Verificar(valida ? r.Tipo == TipoResultadoAsistente.Exito : r.Tipo == TipoResultadoAsistente.Invalida && s.Calls.Count == 0,
            $"pregunta de {texto?.Trim().Length ?? -1} caracteres: {(valida ? "valida" : "rechazada sin llamar")}");
    }
    Verificar(AsistenteCliente.EsPreguntaValida("ab") && !AsistenteCliente.EsPreguntaValida("a"), "EsPreguntaValida");
});

await Caso("404 reinicia la conversacion", async () =>
{
    var cli = new AsistenteCliente(new FakeSession(R(false, 404, null, "x")));
    var id = cli.ConversacionId;
    await cli.EnviarAsync("hola");
    Verificar(cli.ConversacionId != id, "404: nuevo ConversacionId");
});

// Precarga de /itinerarios (S8)
var paradas = new List<ParadaDto> { new() { Id = "P-1", Nombre = "Carmelo" }, new() { Id = "P-2", Nombre = "Mercedes" } };
{
    var ok = BusquedaPrecargada.TryCrear("P-1", "P-2", "2026-12-08", "08:00", out var b);
    Verificar(ok && b!.OrigenId == "P-1" && b.DestinoId == "P-2" && b.Fecha == new DateOnly(2026, 12, 8) && b.Hora == new TimeOnly(8, 0), "query valida completa");
    Verificar(BusquedaPrecargada.TryCrear("P-1", "P-2", "2026-12-08", null, out var sh) && sh!.Hora is null, "hora ausente es valida");
    Verificar(BusquedaPrecargada.TryCrear("P-1", "P-2", "2026-12-08", "", out var sv) && sv!.Hora is null, "hora vacia es valida");
    foreach (var (o, d, f, h, nombre) in new (string?, string?, string?, string?, string)[]
    {
        (null, "P-2", "2026-12-08", "08:00", "sin origen"),
        ("P-1", null, "2026-12-08", "08:00", "sin destino"),
        ("P-1", "P-2", null, "08:00", "sin fecha"),
        ("P-1", "P-2", "08/12/2026", "08:00", "fecha con formato incorrecto"),
        ("P-1", "P-2", "2026-13-40", "08:00", "fecha inexistente"),
        ("P-1", "P-2", "2026-12-08", "8am", "hora invalida"),
        ("P-1", "P-2", "2026-12-08", "25:00", "hora fuera de rango"),
        ("P-1", "P-1", "2026-12-08", "08:00", "origen igual a destino"),
        ("P-1", "P-2", " ", "08:00", "fecha en blanco"),
    })
        Verificar(!BusquedaPrecargada.TryCrear(o, d, f, h, out var x) && x is null, $"rechaza {nombre}");
    BusquedaPrecargada.TryCrear("P-1", "P-2", "2026-12-08", "08:00", out var bb);
    Verificar(bb!.ParadasExisten(paradas), "paradas existentes");
    BusquedaPrecargada.TryCrear("P-1", "P-9", "2026-12-08", "08:00", out var bx);
    Verificar(!bx!.ParadasExisten(paradas) && !bb.ParadasExisten([]), "rechaza paradas inexistentes");

    var sug = new SugerenciaViajeDto { OrigenId = "P-1", DestinoId = "P-2", Fecha = new DateOnly(2026, 12, 8), Salida = new DateTime(2026, 12, 8, 7, 5, 0) };
    var url = BusquedaPrecargada.UrlCompra(sug);
    Verificar(url == "/itinerarios?origen=P-1&destino=P-2&fecha=2026-12-08&hora=07:05" || url == "/itinerarios?origen=P-1&destino=P-2&fecha=2026-12-08&hora=07%3A05", $"URL de compra ({url})");
    var q = System.Web.HttpUtility.ParseQueryString(url[(url.IndexOf('?') + 1)..]);
    Verificar(BusquedaPrecargada.TryCrear(q["origen"], q["destino"], q["fecha"], q["hora"], out var rt)
        && rt!.OrigenId == sug.OrigenId && rt.DestinoId == sug.DestinoId && rt.Fecha == sug.Fecha && rt.Hora == TimeOnly.FromDateTime(sug.Salida), "round-trip sugerencia → URL → query");
    var raro = BusquedaPrecargada.UrlCompra(new SugerenciaViajeDto { OrigenId = "a&b", DestinoId = "c d", Fecha = new DateOnly(2026, 1, 2), Salida = new DateTime(2026, 1, 2, 23, 59, 0) });
    var q2 = System.Web.HttpUtility.ParseQueryString(raro[(raro.IndexOf('?') + 1)..]);
    Verificar(q2["origen"] == "a&b" && q2["destino"] == "c d", "URL escapa ids");

    var itins = new List<ItinerarioDto>
    {
        new() { Salida = new DateTime(2026, 12, 8, 7, 30, 0) },
        new() { Salida = new DateTime(2026, 12, 8, 8, 0, 0) },
        new() { Salida = new DateTime(2026, 12, 8, 9, 0, 0) },
    };
    Verificar(bb.ElegirItinerario(itins) is { } e && e.Salida.Hour == 8, "elige el itinerario con la hora exacta");
    BusquedaPrecargada.TryCrear("P-1", "P-2", "2026-12-08", "08:05", out var b2);
    Verificar(b2!.ElegirItinerario(itins) is null, "sin coincidencia exacta devuelve null");
    BusquedaPrecargada.TryCrear("P-1", "P-2", "2026-12-08", null, out var b3);
    Verificar(b3!.ElegirItinerario(itins) is null, "sin hora no elige nada");
}

Console.WriteLine($"{passed}/{total} PASS");
return passed == total && total > 0 ? 0 : 1;

sealed class FakeSession(params RespuestaApiAdministracion[] responses) : ISesionCliente
{
    public Queue<RespuestaApiAdministracion> Responses { get; } = new(responses);
    public bool Autenticada { get; set; } = true;
    public List<(string Rol, HttpMethod Metodo, string Ruta, string? Json)> Calls { get; } = [];
    public EstadoSesion Estado => new(Autenticada, false, RolIngreso.Pasajero);
    public Task<ResultadoAutenticacion> IngresarAsync(SolicitudIngresoDto solicitud) => throw new NotImplementedException();
    public Task<ResultadoAutenticacion> SalirAsync() => throw new NotImplementedException();
    public Task<ResultadoAutenticacion> ConsultarIdentidadAsync() => throw new NotImplementedException();
    public Task<ResultadoAutenticacion> ProbarPasajeroAsync() => throw new NotImplementedException();
    public Task<ResultadoAutenticacion> ProbarAdministradorAsync() => throw new NotImplementedException();
    public Task<RespuestaApiAdministracion> SolicitarAdministradorAsync(HttpMethod metodo, string ruta, string? json = null)
    { Calls.Add(("admin", metodo, ruta, json)); return Task.FromResult(Responses.Dequeue()); }
    public Task<RespuestaApiAdministracion> SolicitarAutenticadaAsync(HttpMethod metodo, string ruta, string? json = null)
    { Calls.Add(("auth", metodo, ruta, json)); return Task.FromResult(Responses.Dequeue()); }
    public List<TimeSpan> Esperas { get; } = [];
    public Task<RespuestaApiAdministracion> SolicitarAutenticadaAsync(HttpMethod metodo, string ruta, string? json, TimeSpan espera)
    { Esperas.Add(espera); return SolicitarAutenticadaAsync(metodo, ruta, json); }
    public void Descartar() { }
}
