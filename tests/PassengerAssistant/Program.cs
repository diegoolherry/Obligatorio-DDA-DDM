using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using API_Berruti.Controllers.Assistant;
using API_Berruti.DTOs.Assistant;
using API_Berruti.DTOs.Authentication;
using API_Berruti.Models.Assistant;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Assistant;
using API_Berruti.Repositories.Operational;
using API_Berruti.Security.Authentication;
using API_Berruti.Services.Assistant;
using API_Berruti.Services.Location;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MySql.EntityFrameworkCore.Extensions;

// FIN-022: asistente de IA para pasajeros. Pruebas deterministas, sin MySQL ni OpenRouter reales: el servicio y el
// controller reales corren contra repositorios en memoria y un HttpMessageHandler que simula OpenRouter.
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

// Reloj: 2026-11-24 13:00 UTC = 10:00 en Montevideo (UTC-3). Hoy 24/11, mañana 25/11.
var ahora = new DateTime(2026, 11, 24, 13, 0, 0, DateTimeKind.Utc);
var parametrosUbicacion = new ParametrosUbicacion { ZonaHoraria = TimeZoneInfo.FindSystemTimeZoneById("America/Montevideo") };
var hoy = new DateTime(2026, 11, 24);
var manana = hoy.AddDays(1);
const string PasajeroA = "pasajero-publico-a";
const string PasajeroB = "pasajero-publico-b";
const string MensajeNoDisponible = "El asistente no está disponible en este momento. Probá más tarde o usá Buscar itinerario.";

FakeCatalogo NuevoCatalogo()
{
    var catalogo = new FakeCatalogo();
    catalogo.Paradas.AddRange([
        new Parada { Id = "PA-MER", Nombre = "Mercedes" },
        new Parada { Id = "PA-CAR", Nombre = "Carmelo" },
        new Parada { Id = "PA-COL", Nombre = "Colonia" }]);
    catalogo.Tramos.AddRange([
        new Tramo { Id = "TR-1", OrigenId = "PA-CAR", DestinoId = "PA-MER" },
        new Tramo { Id = "TR-2", OrigenId = "PA-COL", DestinoId = "PA-CAR" }]);
    Servicio Servicio(string id, string tramo, DateTime salida) =>
        new() { Id = id, TramoId = tramo, Salida = salida, Llegada = salida.AddMinutes(100), Capacidad = 40 };
    catalogo.Servicios.AddRange([
        Servicio("SV-1", "TR-1", hoy.AddHours(7.5)),
        Servicio("SV-2", "TR-1", hoy.AddHours(12)),
        Servicio("SV-3", "TR-1", manana.AddHours(7.5)),
        Servicio("SV-4", "TR-1", manana.AddHours(9)),
        Servicio("SV-5", "TR-1", manana.AddDays(1).AddHours(8)),
        Servicio("SV-6", "TR-2", manana.AddHours(6))]);
    // TR-2 no tiene tarifa vigente: no se ofrece, igual que en la búsqueda de itinerarios.
    catalogo.Tarifas.Add(new Tarifa { Id = "TA-1", TramoId = "TR-1", Importe = 420m, VigenteDesde = new DateTime(2026, 1, 1), VigenteHasta = new DateTime(2026, 12, 31) });
    return catalogo;
}

string RespuestaOpenRouter(string contenido) =>
    JsonSerializer.Serialize(new { choices = new[] { new { message = new { role = "assistant", content = contenido } } } });

ParametrosOpenRouter Parametros(string? clave = "clave-ficticia", double timeoutSegundos = 5) => new()
{
    ApiKey = clave, Modelo = "openrouter/free", BaseUrl = new Uri("https://openrouter.prueba/api/v1/"), TimeoutSegundos = timeoutSegundos
};

AsistenteService NuevoServicio(FakeMensajesRepository repo, FakeOpenRouterHandler handler, ParametrosOpenRouter? parametros = null)
{
    var catalogo = NuevoCatalogo();
    var openRouter = new OpenRouterService(new HttpClient(handler), parametros ?? Parametros());
    return new AsistenteService(repo, catalogo, new ItinerariosService(catalogo, new RelojPrueba(ahora), parametrosUbicacion), openRouter, new RelojPrueba(ahora), parametrosUbicacion);
}

// ---------- Contexto, historial y persistencia ----------
await Caso("contexto", async () =>
{
    var repo = new FakeMensajesRepository();
    var handler = new FakeOpenRouterHandler(_ => (HttpStatusCode.OK, RespuestaOpenRouter("Hay salidas a las 07:30 y a las 09:00.")));
    var servicio = NuevoServicio(repo, handler);
    var conversacion = Guid.NewGuid();

    var respuesta = await servicio.EnviarAsync(PasajeroA, new PreguntaAsistenteDto { ConversacionId = conversacion, Pregunta = "¿Cómo llego a Mercedes mañana a las 8?" });
    Verificar(respuesta.ConversacionId == conversacion && respuesta.Respuesta == "Hay salidas a las 07:30 y a las 09:00." && respuesta.Sugerencias.Count == 0,
        "S2: la respuesta del modelo vuelve al pasajero con la misma conversación");

    var pedido = handler.Pedidos.Single();
    Verificar(pedido.Autorizacion == "Bearer clave-ficticia" && pedido.Ruta == "https://openrouter.prueba/api/v1/chat/completions",
        "S1/C4: POST a chat/completions con la clave como Bearer, leída de la configuración");
    using var cuerpo = JsonDocument.Parse(pedido.Cuerpo);
    Verificar(cuerpo.RootElement.GetProperty("model").GetString() == "openrouter/free", "C4: se envía el modelo configurado");
    Verificar(cuerpo.RootElement.TryGetProperty("reasoning", out var razonamiento) && !razonamiento.GetProperty("enabled").GetBoolean(),
        "L10: se pide al modelo que no razone, para responder antes");
    var mensajes = cuerpo.RootElement.GetProperty("messages").EnumerateArray().ToList();
    var sistema = mensajes[0].GetProperty("content").GetString()!;
    Verificar(mensajes.Count == 2 && mensajes[0].GetProperty("role").GetString() == "system" && mensajes[1].GetProperty("role").GetString() == "user"
        && mensajes[1].GetProperty("content").GetString() == "¿Cómo llego a Mercedes mañana a las 8?",
        "S2: primera consulta → system + pregunta");
    Verificar(sistema.Contains("P1 Carmelo") && sistema.Contains("P2 Colonia") && sistema.Contains("P3 Mercedes"),
        "S2/C3: el system lista las paradas con códigos cortos");
    Verificar(sistema.Contains("2026-11-24") && sistema.Contains("2026-11-25") && sistema.Contains("12:00–13:40")
        && sistema.Contains("07:30–09:10") && sistema.Contains("09:00–10:40") && sistema.Contains("$420"),
        "S2/C3: el system trae las salidas de hoy y mañana con horarios y tarifa");
    Verificar(!sistema.Contains("2026-11-26") && !sistema.Contains("06:00"),
        "S2/C3: no incluye pasado mañana ni tramos sin tarifa vigente");
    Verificar(sistema.Contains("solo") && sistema.Contains("[[VIAJE") && sistema.Contains("10:00"),
        "S2/C3: indica responder solo con esos datos, el formato de sugerencia y la hora actual");
    Verificar(sistema.Contains("Nunca muestres los códigos") && sistema.Contains("[[VIAJE P1 P3 2026-11-25 07:30]]"),
        "L10: prohíbe mostrar los códigos internos y da un ejemplo real de la marca de viaje");
    Verificar(!pedido.Cuerpo.Contains(PasajeroA), "S5: al modelo no se envía la identidad del pasajero");
    Verificar(repo.Mensajes.Count == 2 && repo.Mensajes[0].Rol == "pasajero" && repo.Mensajes[1].Rol == "asistente"
        && repo.Mensajes.All(m => m.PasajeroId == PasajeroA && m.ConversacionId == conversacion && m.FechaUtc == ahora) && repo.Guardados == 1,
        "S3: pregunta y respuesta se guardan juntas, en un único guardado, asociadas al pasajero");

    // Historial largo: se envían solo los últimos 10 mensajes, en orden.
    var larga = Guid.NewGuid();
    for (var i = 1; i <= 12; i++)
        repo.Mensajes.Add(new MensajeAsistente { Id = 100 + i, ConversacionId = larga, PasajeroId = PasajeroA, Rol = i % 2 == 1 ? "pasajero" : "asistente", Contenido = $"m{i}", FechaUtc = ahora.AddMinutes(-20 + i) });
    await servicio.EnviarAsync(PasajeroA, new PreguntaAsistenteDto { ConversacionId = larga, Pregunta = "¿Y a la vuelta?" });
    using var cuerpo2 = JsonDocument.Parse(handler.Pedidos[^1].Cuerpo);
    var enviados = cuerpo2.RootElement.GetProperty("messages").EnumerateArray().ToList();
    Verificar(enviados.Count == 12 && enviados[0].GetProperty("role").GetString() == "system"
        && enviados.Skip(1).Take(10).Select(m => m.GetProperty("content").GetString()).SequenceEqual(Enumerable.Range(3, 10).Select(i => $"m{i}"))
        && enviados[1].GetProperty("role").GetString() == "user" && enviados[2].GetProperty("role").GetString() == "assistant"
        && enviados[11].GetProperty("content").GetString() == "¿Y a la vuelta?",
        "S3: se envían system + los últimos 10 mensajes en orden + la pregunta nueva");

    var historial = await servicio.HistorialAsync(PasajeroA, conversacion);
    Verificar(historial.Select(m => m.Rol).SequenceEqual(["pasajero", "asistente"]) && historial[1].Contenido == "Hay salidas a las 07:30 y a las 09:00.",
        "S3: el dueño lee su historial en orden");
});

// ---------- Sugerencias verificadas ----------
await Caso("sugerencias", async () =>
{
    var repo = new FakeMensajesRepository();
    const string contenido = "A las 8 no hay, pero tenés estas:\n[[VIAJE P1 P3 2026-11-25 07:30]]\n[[VIAJE P1 P3 2026-11-25 09:00]]\n"
        + "[[VIAJE P1 P3 2026-11-25 07:30]] [[VIAJE P1 P3 2026-11-25 08:00]] [[VIAJE P9 P3 2026-11-25 07:30]] "
        + "[[VIAJE P1 P3 2026-11-26 08:00]] [[VIAJE P1 P3 2026-11-24 07:30]] [[otra cosa]]\nConfirmá en Buscar itinerario.";
    var handler = new FakeOpenRouterHandler(_ => (HttpStatusCode.OK, RespuestaOpenRouter(contenido)));
    var respuesta = await NuevoServicio(repo, handler).EnviarAsync(PasajeroA, new PreguntaAsistenteDto { ConversacionId = Guid.NewGuid(), Pregunta = "Carmelo a Mercedes mañana 8" });

    Verificar(respuesta.Sugerencias.Count == 2, "S8/C3: solo quedan los viajes que existen (hora exacta, códigos válidos, hoy o mañana, futuros, sin repetir)");
    var primera = respuesta.Sugerencias[0];
    Verificar(primera.OrigenId == "PA-CAR" && primera.OrigenNombre == "Carmelo" && primera.DestinoId == "PA-MER" && primera.DestinoNombre == "Mercedes"
        && primera.Fecha == new DateOnly(2026, 11, 25) && primera.Salida == manana.AddHours(7.5) && primera.Llegada == manana.AddHours(7.5).AddMinutes(100)
        && primera.PrecioTotal == 420m && !primera.PrecioEstimado && !primera.ConTransbordo,
        "S8/C1: la sugerencia trae horario y precio de la búsqueda real, no del texto del modelo");
    Verificar(respuesta.Sugerencias[1].Salida == manana.AddHours(9), "S8: la segunda sugerencia es la de las 09:00");
    Verificar(!respuesta.Respuesta.Contains("[[") && !respuesta.Respuesta.Contains("]]")
        && respuesta.Respuesta.StartsWith("A las 8 no hay, pero tenés estas:") && respuesta.Respuesta.EndsWith("Confirmá en Buscar itinerario."),
        "C3: las marcas se quitan del texto");
    Verificar(repo.Mensajes[1].Contenido == respuesta.Respuesta, "C2: el historial guarda el texto sin marcas");
});

// ---------- Fallas de OpenRouter → no disponible, nada guardado ----------
await Caso("fallas", async () =>
{
    async Task<bool> FallaSinGuardar(FakeOpenRouterHandler handler, ParametrosOpenRouter? parametros = null)
    {
        var repo = new FakeMensajesRepository();
        try
        {
            await NuevoServicio(repo, handler, parametros).EnviarAsync(PasajeroA, new PreguntaAsistenteDto { ConversacionId = Guid.NewGuid(), Pregunta = "Hola, ¿hay viajes?" });
            return false;
        }
        catch (AsistenteNoDisponibleException) { return repo.Mensajes.Count == 0 && repo.Guardados == 0; }
    }

    Verificar(await FallaSinGuardar(new FakeOpenRouterHandler(_ => ((HttpStatusCode)429, "{\"error\":{\"message\":\"Rate limit exceeded\"}}"))),
        "S5: cuota agotada (429) → no disponible y nada guardado");
    Verificar(await FallaSinGuardar(new FakeOpenRouterHandler(_ => (HttpStatusCode.InternalServerError, "boom"))), "S5: error 500 de OpenRouter → no disponible");
    Verificar(await FallaSinGuardar(new FakeOpenRouterHandler(_ => (HttpStatusCode.Unauthorized, "{\"error\":\"No auth credentials found\"}"))), "S5: clave rechazada (401) → no disponible");
    Verificar(await FallaSinGuardar(new FakeOpenRouterHandler(_ => (HttpStatusCode.OK, RespuestaOpenRouter("   ")))), "S5: contenido vacío → no disponible");
    Verificar(await FallaSinGuardar(new FakeOpenRouterHandler(_ => (HttpStatusCode.OK, "{\"choices\":[]}"))), "S5: respuesta sin choices → no disponible");
    Verificar(await FallaSinGuardar(new FakeOpenRouterHandler(_ => (HttpStatusCode.OK, "no es json"))), "S5: respuesta inválida → no disponible");
    Verificar(await FallaSinGuardar(new FakeOpenRouterHandler(_ => (HttpStatusCode.OK, RespuestaOpenRouter("[[VIAJE P1 P3 2026-11-25 08:00]]")))),
        "C3: si al quitar las marcas no queda texto ni sugerencias → no disponible");
    var lento = new FakeOpenRouterHandler(_ => (HttpStatusCode.OK, RespuestaOpenRouter("tarde"))) { Demora = TimeSpan.FromSeconds(10) };
    Verificar(await FallaSinGuardar(lento, Parametros(timeoutSegundos: 0.2)), "S5: supera el tiempo de espera configurado → no disponible");
    var sinClave = new FakeOpenRouterHandler(_ => (HttpStatusCode.OK, RespuestaOpenRouter("hola")));
    Verificar(await FallaSinGuardar(sinClave, Parametros(clave: null)) && sinClave.Pedidos.Count == 0, "S1/S5: sin OpenRouter:ApiKey → no disponible, sin llamar");
});

// ---------- HTTP real: autorización, conversaciones ajenas, 400 y 502 ----------
await Caso("http", async () =>
{
    const string clave = "clave-sintetica-solo-pruebas-0123456789-abcdef";
    var configuracion = new Dictionary<string, string?>
    {
        ["Jwt:Key"] = clave, ["Jwt:Issuer"] = "berruti-api-prueba", ["Jwt:Audience"] = "berruti-clientes-prueba",
        ["ConnectionStrings:Berruti"] = "Server=localhost;Database=berrutilocal;User ID=berruti_app;Password=ficticia-no-conexion"
    };
    var repo = new FakeMensajesRepository();
    var respuestaModelo = (HttpStatusCode.OK, RespuestaOpenRouter("Respuesta de prueba"));
    var handler = new FakeOpenRouterHandler(_ => respuestaModelo);
    var catalogo = NuevoCatalogo();
    var builder = WebApplication.CreateBuilder();
    builder.WebHost.UseUrls("http://127.0.0.1:0");
    builder.Logging.ClearProviders();
    builder.Configuration.AddInMemoryCollection(configuracion);
    builder.Services.AgregarAutenticacionLocal(builder.Configuration, builder.Environment);
    builder.Services.AddSingleton<API_Berruti.Repositories.Authentication.IVersionesCredencialRepository>(new VersionesSinCambios());
    builder.Services.AddControllers().AddApplicationPart(typeof(AsistenteController).Assembly)
        .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false)));
    builder.Services.AddSingleton<TimeProvider>(new RelojPrueba(ahora));
    builder.Services.AddSingleton(parametrosUbicacion);
    builder.Services.AddSingleton<IMensajesAsistenteRepository>(repo);
    builder.Services.AddSingleton<IBusquedaItinerariosRepository>(catalogo);
    builder.Services.AddScoped<IItinerariosService, ItinerariosService>();
    builder.Services.AddSingleton<IOpenRouterService>(new OpenRouterService(new HttpClient(handler), Parametros()));
    builder.Services.AddScoped<IAsistenteService, AsistenteService>();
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
        async Task<(HttpStatusCode Estado, string Cuerpo)> Enviar(HttpMethod metodo, string ruta, string? token, object? cuerpo = null)
        {
            using var pedido = new HttpRequestMessage(metodo, ruta);
            if (token is not null) pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (cuerpo is not null) pedido.Content = new StringContent(JsonSerializer.Serialize(cuerpo), Encoding.UTF8, "application/json");
            using var respuesta = await http.SendAsync(pedido);
            return (respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync());
        }
        object Pregunta(Guid id, string texto) => new { conversacionId = id, pregunta = texto };

        var conversacionA = Guid.NewGuid();
        var pregunta = Pregunta(conversacionA, "¿Hay viajes a Mercedes?");
        Verificar((await Enviar(HttpMethod.Post, "/api/asistente/enviar", null, pregunta)).Estado == HttpStatusCode.Unauthorized, "S4: sin sesión → 401");
        Verificar((await Enviar(HttpMethod.Post, "/api/asistente/enviar", Token("admin-publico", RolIngreso.Administrador), pregunta)).Estado == HttpStatusCode.Forbidden,
            "S4: un administrador → 403");
        Verificar((await Enviar(HttpMethod.Get, $"/api/asistente/historial/{conversacionA}", Token("cobrador-publico", RolIngreso.Cobrador))).Estado == HttpStatusCode.Forbidden,
            "S4: un cobrador no lee historiales → 403");
        Verificar(handler.Pedidos.Count == 0 && repo.Mensajes.Count == 0, "S4: 401/403 no llegan a OpenRouter ni guardan");

        var (estadoA, cuerpoA) = await Enviar(HttpMethod.Post, "/api/asistente/enviar", Token(PasajeroA, RolIngreso.Pasajero), pregunta);
        using (var json = JsonDocument.Parse(cuerpoA))
            Verificar(estadoA == HttpStatusCode.OK && json.RootElement.GetProperty("conversacionId").GetGuid() == conversacionA
                && json.RootElement.GetProperty("respuesta").GetString() == "Respuesta de prueba"
                && json.RootElement.GetProperty("sugerencias").GetArrayLength() == 0,
                "S1/C1: pasajero → 200 con el DTO propio (conversacionId, respuesta, sugerencias)");

        // Pasajero B no lee ni continúa la conversación de A.
        var llamadas = handler.Pedidos.Count;
        var guardados = repo.Guardados;
        Verificar((await Enviar(HttpMethod.Get, $"/api/asistente/historial/{conversacionA}", Token(PasajeroB, RolIngreso.Pasajero))).Estado == HttpStatusCode.NotFound,
            "S4: otro pasajero no lee una conversación ajena → 404");
        var (estadoB, cuerpoB) = await Enviar(HttpMethod.Post, "/api/asistente/enviar", Token(PasajeroB, RolIngreso.Pasajero), Pregunta(conversacionA, "Quiero seguir esta charla"));
        Verificar(estadoB == HttpStatusCode.NotFound && !cuerpoB.Contains("Respuesta de prueba"), "S4: otro pasajero no continúa una conversación ajena → 404");
        Verificar(handler.Pedidos.Count == llamadas && repo.Guardados == guardados && repo.Mensajes.All(m => m.PasajeroId == PasajeroA),
            "S4: el intento ajeno no llama a OpenRouter ni guarda mensajes");
        var (estadoHist, cuerpoHist) = await Enviar(HttpMethod.Get, $"/api/asistente/historial/{conversacionA}", Token(PasajeroA, RolIngreso.Pasajero));
        Verificar(estadoHist == HttpStatusCode.OK && cuerpoHist.Contains("\"rol\":\"pasajero\"") && cuerpoHist.Contains("\"rol\":\"asistente\"") && !cuerpoHist.Contains(PasajeroA),
            "S4: el dueño lee su historial sin datos de identidad");
        Verificar((await Enviar(HttpMethod.Get, $"/api/asistente/historial/{Guid.NewGuid()}", Token(PasajeroA, RolIngreso.Pasajero))).Estado == HttpStatusCode.NotFound,
            "C1: historial de una conversación inexistente → 404");

        // Validación de entrada.
        var tokenA = Token(PasajeroA, RolIngreso.Pasajero);
        Verificar((await Enviar(HttpMethod.Post, "/api/asistente/enviar", tokenA, Pregunta(Guid.Empty, "Hola, ¿hay viajes?"))).Estado == HttpStatusCode.BadRequest, "C1: conversación vacía → 400");
        Verificar((await Enviar(HttpMethod.Post, "/api/asistente/enviar", tokenA, Pregunta(Guid.NewGuid(), "a"))).Estado == HttpStatusCode.BadRequest, "C1: pregunta de 1 carácter → 400");
        Verificar((await Enviar(HttpMethod.Post, "/api/asistente/enviar", tokenA, Pregunta(Guid.NewGuid(), new string('x', 1001)))).Estado == HttpStatusCode.BadRequest, "C1: pregunta de 1001 caracteres → 400");
        Verificar((await Enviar(HttpMethod.Post, "/api/asistente/enviar", tokenA, Pregunta(Guid.NewGuid(), new string('x', 1000)))).Estado == HttpStatusCode.OK, "C1: pregunta de 1000 caracteres → 200");

        // OpenRouter con cuota agotada → 502 sin detalles internos, y la búsqueda de itinerarios no depende del asistente.
        respuestaModelo = ((HttpStatusCode)429, "{\"error\":{\"message\":\"Rate limit exceeded: free-models-per-day\"}}");
        var antes = repo.Mensajes.Count;
        var (estado502, cuerpo502) = await Enviar(HttpMethod.Post, "/api/asistente/enviar", tokenA, Pregunta(Guid.NewGuid(), "¿Hay viajes hoy?"));
        using (var json = JsonDocument.Parse(cuerpo502))
            Verificar(estado502 == HttpStatusCode.BadGateway && json.RootElement.GetProperty("mensaje").GetString() == MensajeNoDisponible
                && !cuerpo502.Contains("Rate limit") && !cuerpo502.Contains("429") && repo.Mensajes.Count == antes,
                "S5: cuota agotada → 502 con mensaje claro, sin detalles internos y sin guardar");
    }
    finally
    {
        await app.StopAsync();
    }
});

// ---------- Hallazgos de la verificación independiente (T3) ----------
await Caso("verificacion", async () =>
{
    var porDefecto = ParametrosOpenRouter.Desde(new ConfigurationBuilder().Build());
    Verificar(porDefecto.TimeoutSegundos == 40 && porDefecto.Modelo.EndsWith(":free") && porDefecto.ApiKey is null,
        "C4/L10: sin configuración, modelo gratuito fijo y espera de 40 s (menor que los 45 s del chat Web)");
    ParametrosOpenRouter ConModelo(string modelo) => ParametrosOpenRouter.Desde(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["OpenRouter:Modelo"] = modelo }).Build());
    var rechazaPago = false;
    try { ConModelo("openai/gpt-5"); } catch (InvalidOperationException) { rechazaPago = true; }
    Verificar(rechazaPago, "L10: un modelo que no es gratuito se rechaza al arrancar (nunca se paga)");
    Verificar(ConModelo("openrouter/free").Modelo == "openrouter/free" && ConModelo("nvidia/nemotron-3.5-lightning:free").Modelo == "nvidia/nemotron-3.5-lightning:free",
        "L10: se aceptan openrouter/free y cualquier modelo :free");

    // Registro del motivo de un 502, sin la clave ni el contenido.
    var registro = new RegistroPrueba();
    var conRegistro = new OpenRouterService(new HttpClient(new FakeOpenRouterHandler(_ => ((HttpStatusCode)429, "{}"))), Parametros(), registro);
    try { await conRegistro.ResponderAsync([new MensajeModelo("user", "hola secreta")]); } catch (AsistenteNoDisponibleException) { }
    Verificar(registro.Lineas.Count == 1 && registro.Lineas[0].Contains("429") && !registro.Lineas[0].Contains("clave-ficticia") && !registro.Lineas[0].Contains("hola secreta"),
        "L10: un 502 deja en el log el motivo (estado HTTP) sin la clave ni el texto del pasajero");
    ParametrosOpenRouter ConBase(string url) => ParametrosOpenRouter.Desde(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["OpenRouter:BaseUrl"] = url }).Build());
    var rechazaHttp = false;
    try { ConBase("http://openrouter.example/api/v1/"); } catch (InvalidOperationException) { rechazaHttp = true; }
    Verificar(rechazaHttp, "S1: una BaseUrl http remota se rechaza (la clave viajaría sin cifrar)");
    Verificar(ConBase("http://127.0.0.1:9911/api/v1/").BaseUrl.IsLoopback, "S1: http solo se admite en loopback (OpenRouter simulado local)");

    // Conversación con mensajes de dos pasajeros (posible tras una carrera): cada uno ve y envía solo lo suyo.
    var repo = new FakeMensajesRepository();
    var mezclada = Guid.NewGuid();
    repo.Mensajes.Add(new MensajeAsistente { Id = 1, ConversacionId = mezclada, PasajeroId = PasajeroA, Rol = "pasajero", Contenido = "pregunta de A", FechaUtc = ahora });
    repo.Mensajes.Add(new MensajeAsistente { Id = 2, ConversacionId = mezclada, PasajeroId = PasajeroA, Rol = "asistente", Contenido = "respuesta a A", FechaUtc = ahora });
    repo.Mensajes.Add(new MensajeAsistente { Id = 3, ConversacionId = mezclada, PasajeroId = PasajeroB, Rol = "pasajero", Contenido = "secreto de B", FechaUtc = ahora });
    repo.Mensajes.Add(new MensajeAsistente { Id = 4, ConversacionId = mezclada, PasajeroId = PasajeroB, Rol = "asistente", Contenido = "respuesta a B", FechaUtc = ahora });
    var handler = new FakeOpenRouterHandler(_ => (HttpStatusCode.OK, RespuestaOpenRouter("ok")));
    var servicio = NuevoServicio(repo, handler);
    var historial = await servicio.HistorialAsync(PasajeroA, mezclada);
    Verificar(historial.Count == 2 && historial.All(m => !m.Contenido.Contains("B")), "S4: el historial trae solo los mensajes del pasajero que consulta");
    await servicio.EnviarAsync(PasajeroA, new PreguntaAsistenteDto { ConversacionId = mezclada, Pregunta = "¿Y mañana?" });
    Verificar(!handler.Pedidos[^1].Cuerpo.Contains("secreto de B") && !handler.Pedidos[^1].Cuerpo.Contains("respuesta a B"),
        "S4/S5: al modelo no llegan mensajes de otro pasajero");

    // Carrera: otro pasajero guarda primero en la misma conversación nueva mientras OpenRouter responde → 404, nada guardado.
    var repoCarrera = new FakeMensajesRepository();
    var nueva = Guid.NewGuid();
    var handlerCarrera = new FakeOpenRouterHandler(_ =>
    {
        repoCarrera.Mensajes.Add(new MensajeAsistente { Id = 50, ConversacionId = nueva, PasajeroId = PasajeroB, Rol = "pasajero", Contenido = "de B", FechaUtc = ahora });
        return (HttpStatusCode.OK, RespuestaOpenRouter("respuesta"));
    });
    var perdio = false;
    try { await NuevoServicio(repoCarrera, handlerCarrera).EnviarAsync(PasajeroA, new PreguntaAsistenteDto { ConversacionId = nueva, Pregunta = "Hola, ¿hay viajes?" }); }
    catch (KeyNotFoundException) { perdio = true; }
    Verificar(perdio && repoCarrera.Guardados == 0 && repoCarrera.Mensajes.All(m => m.PasajeroId == PasajeroB),
        "S4: si otro pasajero tomó la conversación mientras respondía el modelo → 404 y no se guarda");

    // Muchas marcas sin coincidencia: se prueban como máximo 6 búsquedas.
    var marcas = string.Join(" ", Enumerable.Range(0, 30).Select(i => $"[[VIAJE P1 P3 2026-11-25 {i / 6 + 13:00}:{i % 6 * 10 + 1:00}]]"));
    var catalogo = NuevoCatalogo();
    var openRouter = new OpenRouterService(new HttpClient(new FakeOpenRouterHandler(_ => (HttpStatusCode.OK, RespuestaOpenRouter("Sin coincidencias " + marcas)))), Parametros());
    var conTope = new AsistenteService(new FakeMensajesRepository(), catalogo, new ItinerariosService(catalogo, new RelojPrueba(ahora), parametrosUbicacion), openRouter, new RelojPrueba(ahora), parametrosUbicacion);
    var respuestaTope = await conTope.EnviarAsync(PasajeroA, new PreguntaAsistenteDto { ConversacionId = Guid.NewGuid(), Pregunta = "Muchas opciones" });
    Verificar(respuestaTope.Sugerencias.Count == 0 && catalogo.ConsultasServicios <= 7,
        "C3: un texto con muchas marcas dispara como máximo 6 búsquedas (más la del contexto)");
});

// ---------- L11: viaje detectado, botones sin marca y texto limpio (recorrido con modelo real) ----------
await Caso("viaje detectado", async () =>
{
    var porDefecto = ParametrosOpenRouter.Desde(new ConfigurationBuilder().Build());
    Verificar(porDefecto.Modelo == "nvidia/nemotron-3.5-lightning:free"
        && porDefecto.Alternativos.SequenceEqual(["google/gemma-4-26b-a4b-it:free", "openrouter/free"]),
        "L11: modelo gratuito rápido por defecto, con alternativas gratuitas ante un 429");

    var repo = new FakeMensajesRepository();
    var respuestas = new Queue<string>([
        "Mañana tenés **P1 Carmelo → P3 Mercedes**:\n- 07:30–09:10 (directo)\n- 9:00 también. A las 08:00 no hay.",
        "Más tarde no hay otra salida directa."]);
    var handler = new FakeOpenRouterHandler(_ => (HttpStatusCode.OK, RespuestaOpenRouter(respuestas.Dequeue())));
    var servicio = NuevoServicio(repo, handler, Parametros() with { Alternativos = ["x/y:free"] });
    var conversacion = Guid.NewGuid();
    var r1 = await servicio.EnviarAsync(PasajeroA, new PreguntaAsistenteDto { ConversacionId = conversacion, Pregunta = "¿Cómo llego de carmelo a MERCEDES mañana a las 8?" });

    using var cuerpo = JsonDocument.Parse(handler.Pedidos[0].Cuerpo);
    var sistema = cuerpo.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
    Verificar(cuerpo.RootElement.GetProperty("models").EnumerateArray().Select(m => m.GetString()).SequenceEqual(["openrouter/free", "x/y:free"]),
        "L11: OpenRouter recibe el modelo y sus alternativas gratuitas");
    Verificar(sistema.Contains("Itinerarios reales de Carmelo a Mercedes para 2026-11-25") && sistema.Contains("07:30–09:10 $420 directo")
        && sistema.Contains("09:00–10:40 $420 directo"),
        "L11: la API detecta origen, destino y día (sin mayúsculas ni tildes) y agrega los itinerarios reales");
    Verificar(!sistema.Contains("Salidas disponibles") && !sistema.Contains("12:00–13:40"),
        "L12: con un viaje detectado no se manda la grilla general (el modelo tomaba horarios de otros tramos)");
    Verificar(r1.Sugerencias.Select(s => s.Salida).SequenceEqual([manana.AddHours(7.5), manana.AddHours(9)]),
        "L11: sin marcas, cada hora real nombrada (también en viñetas «- 07:30–09:10») genera su botón; 08:00 no existe y 09:10 es llegada");
    Verificar(r1.Respuesta == "Mañana tenés Carmelo → Mercedes:\n- 07:30–09:10 (directo)\n- 9:00 también. A las 08:00 no hay.",
        "L11: se quitan los códigos internos de parada y el Markdown");

    var r2 = await servicio.EnviarAsync(PasajeroA, new PreguntaAsistenteDto { ConversacionId = conversacion, Pregunta = "¿y más tarde?" });
    using var cuerpo2 = JsonDocument.Parse(handler.Pedidos[1].Cuerpo);
    Verificar(cuerpo2.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!.Contains("Itinerarios reales de Carmelo a Mercedes para 2026-11-25")
        && r2.Sugerencias.Count == 0,
        "L11: la repregunta sin paradas usa el viaje de la pregunta anterior del pasajero");

    // L13: una llegada escrita en prosa («llega a las 09:00») no es una salida, aunque coincida con otra salida real.
    var prosa = new FakeOpenRouterHandler(_ => (HttpStatusCode.OK, RespuestaOpenRouter("La de las 07:30 llega a las 09:00; la otra llegando a las 9:00 no existe, hasta las 09:00 no hay más.")));
    var r4 = await NuevoServicio(new FakeMensajesRepository(), prosa).EnviarAsync(PasajeroA, new PreguntaAsistenteDto { ConversacionId = Guid.NewGuid(), Pregunta = "De Carmelo a Mercedes mañana" });
    Verificar(r4.Sugerencias.Select(s => s.Salida).SequenceEqual([manana.AddHours(7.5)]),
        "L13: «llega a las», «llegando a las» y «hasta las» marcan llegadas: no generan botón");

    var sinRuta = new FakeOpenRouterHandler(_ => (HttpStatusCode.OK, RespuestaOpenRouter("Hay salidas a las 07:30.")));
    var r3 = await NuevoServicio(new FakeMensajesRepository(), sinRuta).EnviarAsync(PasajeroA, new PreguntaAsistenteDto { ConversacionId = Guid.NewGuid(), Pregunta = "¿Qué horarios hay mañana?" });
    Verificar(r3.Sugerencias.Count == 0 && !JsonDocument.Parse(sinRuta.Pedidos[0].Cuerpo).RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!.Contains("Itinerarios reales de"),
        "L11: sin dos paradas reconocibles no se agrega bloque ni botones por hora");
});

// ---------- SQL generado (sin conexión) ----------
await Caso("sql", () =>
{
    using var contexto = new API_Berruti.Data.BerrutiDbContext(new DbContextOptionsBuilder<API_Berruti.Data.BerrutiDbContext>()
        .UseMySQL("server=localhost;port=3306;database=berrutilocal;user=berruti_app;password=sin-conexion").Options);
    var conversacion = Guid.Parse("11111111-2222-3333-4444-555555555555");
    var sql = MensajesAsistenteRepository.ConsultaConversacion(contexto, conversacion, "US-1").ToQueryString();
    Verificar(sql.Contains("`mensaje_asistente`") && sql.Contains("`conversacion_id`") && sql.Contains("11111111-2222-3333-4444-555555555555") && sql.Contains("ORDER BY")
        && sql.Contains("`pasajero_id` = 'US-1'"),
        "C2/S4: el historial se lee de mensaje_asistente filtrando por conversación y por pasajero, ordenado");
    var tabla = contexto.Model.FindEntityType(typeof(MensajeAsistente))!;
    Verificar(tabla.GetTableName() == "mensaje_asistente" && tabla.GetIndexes().Any(i => i.Properties.Select(p => p.Name).SequenceEqual(["ConversacionId", "Id"])),
        "C2: tabla mensaje_asistente con índice por conversación");
    return Task.CompletedTask;
});

// ---------- contrato estático ----------
Verificar(typeof(AsistenteController).GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), false)
    .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>().SingleOrDefault()?.Roles == "Pasajero",
    "S4: AsistenteController exige el rol Pasajero");

Console.WriteLine($"{comprobaciones - fallos}/{comprobaciones} PASS");
return fallos == 0 ? 0 : 1;

// ---------- dobles ----------
sealed class RelojPrueba(DateTime inicial) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(inicial.Ticks, TimeSpan.Zero);
}

sealed class FakeMensajesRepository : IMensajesAsistenteRepository
{
    public List<MensajeAsistente> Mensajes { get; } = [];
    public int Guardados { get; private set; }

    public Task<string?> ObtenerPropietarioAsync(Guid conversacionId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Mensajes.FirstOrDefault(m => m.ConversacionId == conversacionId)?.PasajeroId);

    public Task<List<MensajeAsistente>> ListarAsync(Guid conversacionId, string pasajeroId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Mensajes.Where(m => m.ConversacionId == conversacionId && m.PasajeroId == pasajeroId).OrderBy(m => m.Id).ToList());

    public Task AgregarParAsync(MensajeAsistente pregunta, MensajeAsistente respuesta, CancellationToken cancellationToken = default)
    {
        pregunta.Id = Mensajes.Count == 0 ? 1 : Mensajes.Max(m => m.Id) + 1;
        respuesta.Id = pregunta.Id + 1;
        Mensajes.Add(pregunta);
        Mensajes.Add(respuesta);
        Guardados++;
        return Task.CompletedTask;
    }
}

sealed class FakeCatalogo : IBusquedaItinerariosRepository
{
    public List<Parada> Paradas { get; } = [];
    public List<Tramo> Tramos { get; } = [];
    public List<Servicio> Servicios { get; } = [];
    public List<Tarifa> Tarifas { get; } = [];
    public Task<List<Parada>> ListarParadasAsync() => Task.FromResult(Paradas.ToList());
    public Task<List<Tramo>> ListarTramosAsync() => Task.FromResult(Tramos.ToList());
    public int ConsultasServicios { get; private set; }
    public Task<List<Servicio>> ListarServiciosAsync(DateTime desde, DateTime hasta)
    {
        ConsultasServicios++;
        return Task.FromResult(Servicios.Where(s => s.Salida >= desde && s.Salida < hasta).ToList());
    }
    public Task<List<Tarifa>> ListarTarifasVigentesAsync(DateTime dia) =>
        Task.FromResult(Tarifas.Where(t => t.VigenteDesde.Date <= dia && t.VigenteHasta.Date >= dia).ToList());
}

sealed class RegistroPrueba : Microsoft.Extensions.Logging.ILogger<OpenRouterService>
{
    public List<string> Lineas { get; } = [];
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Lineas.Add(formatter(state, exception));
}

sealed record PedidoRegistrado(string Ruta, string? Autorizacion, string Cuerpo);

sealed class FakeOpenRouterHandler(Func<HttpRequestMessage, (HttpStatusCode Estado, string Cuerpo)> responder) : HttpMessageHandler
{
    public List<PedidoRegistrado> Pedidos { get; } = [];
    public TimeSpan Demora { get; init; } = TimeSpan.Zero;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Pedidos.Add(new PedidoRegistrado(request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(),
            request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
        if (Demora > TimeSpan.Zero) await Task.Delay(Demora, cancellationToken);
        var (estado, cuerpo) = responder(request);
        return new HttpResponseMessage(estado) { Content = new StringContent(cuerpo, Encoding.UTF8, "application/json") };
    }
}

// FIN-044: la autenticación consulta la versión de credencial; estas cuentas ficticias nunca restablecieron su contraseña.
sealed class VersionesSinCambios : API_Berruti.Repositories.Authentication.IVersionesCredencialRepository
{
    public Task<int?> ConsultarAsync(string identificadorPublico, CancellationToken cancellationToken) => Task.FromResult<int?>(0);
}
