using System.Net;
using Microsoft.AspNetCore.Builder;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Web_App.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Web_App.Models.Authentication;
using Web_App.Services.Authentication;

int checks = 0, failures = 0;
void Check(bool condition, string name)
{
    checks++;
    if (!condition) { failures++; Console.Error.WriteLine($"FAIL {name}"); }
    else Console.WriteLine($"PASS {name}");
}
// El identificador público sigue siendo opaco (43 caracteres); el token ahora es un JWT compacto (header.payload.firma).
const string id = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
const string token = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiJ1c3VhcmlvLV8tIn0.c2lnbmF0dXJlLV8";
string Success() => JsonSerializer.Serialize(new { identificadorUsuario = id, rol = "pasajero", token, venceEnUtc = new TestClock().GetUtcNow().AddDays(1).ToString("yyyy-MM-ddTHH:mm:ss.ffffff'Z'") });
const string identity = "{\"identificadorUsuario\":\"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA\",\"rol\":\"pasajero\"}";
SolicitudIngresoDto Input() => new() { Correo = "prueba@example.invalid", Contrasena = "ficticia" };
HttpResponseMessage Response(int status, string body = "") => new((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
ServiceProvider Provider(FakeHandler handler, string? url = "https://api.example.invalid/")
{
    var services = new ServiceCollection();
    services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Api:BaseUrl"] = url }).Build());
    services.AddLogging();
    services.AddSingleton<TimeProvider>(new TestClock());
    services.AddHttpClient("Autenticacion").ConfigurePrimaryHttpMessageHandler(() => handler);
    services.AddScoped<ISesionCliente, SesionCliente>();
    return services.BuildServiceProvider();
}
var fake = new FakeHandler();
using var provider = Provider(fake);
using var scope = provider.CreateScope();
var service = scope.ServiceProvider.GetRequiredService<ISesionCliente>();
Check(!service.Estado.Autenticada, "new circuit anonymous");
fake.Reply = _ => Task.FromResult(Response(200, Success()));
var result = await service.IngresarAsync(Input());
Check(result.Exito && result.EstadoHttp == 200 && service.Estado.Autenticada, "validated login commits session");
Check(fake.LastMethod == "POST" && fake.LastPath == "/api/autenticacion/ingreso" && fake.LastBearer == null, "login exact request without bearer");
Check(fake.LastBody == "{\"correo\":\"prueba@example.invalid\",\"contrasena\":\"ficticia\"}", "exact typed request body");
fake.Reply = _ => Task.FromResult(Response(200, identity));
result = await service.ProbarPasajeroAsync();
Check(result.Exito && fake.LastMethod == "GET" && fake.LastPath == "/api/autenticacion/prueba-pasajero" && fake.LastBearer == "Bearer " + token, "protected passenger request");
fake.Reply = _ => Task.FromResult(Response(403));
result = await service.ProbarAdministradorAsync();
Check(!result.Exito && result.EstadoHttp == 403 && result.Codigo == "denegado" && service.Estado.Autenticada && fake.LastPath == "/api/autenticacion/prueba-administrador", "server role denial preserves session");
fake.Reply = _ => throw new HttpRequestException("fictitious private detail");
result = await service.SalirAsync();
Check(!result.Exito && result.Mensaje.Contains("no confirmada") && !result.Mensaje.Contains("private") && service.Estado.Autenticada, "failed logout retains safe retry, sanitized uncertainty");
fake.Reply = _ => Task.FromResult(Response(204));
result = await service.SalirAsync();
Check(result.Exito && result.EstadoHttp == 204 && !service.Estado.Autenticada && fake.LastMethod == "POST" && fake.LastPath == "/api/autenticacion/salida" && fake.LastBearer == "Bearer " + token, "confirmed logout clears memory");
int calls = fake.Calls;
result = await service.ConsultarIdentidadAsync();
Check(!result.Exito && fake.Calls == calls, "no authorization after logout");
// FIN-024: la API desplegada emite "ahora + 7 días" con su propio reloj; unos segundos de desfase no invalidan la sesión.
string ConVence(TimeSpan desdeAhora) => JsonSerializer.Serialize(new { identificadorUsuario = id, rol = "pasajero", token,
    venceEnUtc = new TestClock().GetUtcNow().Add(desdeAhora).ToString("yyyy-MM-ddTHH:mm:ss.ffffff'Z'") });
foreach (var (desdeAhora, acepta, nombre) in new[]
{
    (TimeSpan.FromDays(7) + TimeSpan.FromSeconds(2), true, "7 days plus 2 s of server clock skew"),
    (TimeSpan.FromDays(7) + TimeSpan.FromMinutes(5), true, "7 days plus the 5 min tolerance"),
    (TimeSpan.FromDays(7) + TimeSpan.FromMinutes(6), false, "beyond 7 days plus the 5 min tolerance"),
})
{
    using var alcanceReloj = provider.CreateScope();
    var sesionReloj = alcanceReloj.ServiceProvider.GetRequiredService<ISesionCliente>();
    fake.Reply = _ => Task.FromResult(Response(200, ConVence(desdeAhora)));
    var ingreso = await sesionReloj.IngresarAsync(Input());
    Check(ingreso.Exito == acepta && sesionReloj.Estado.Autenticada == acepta &&
        (acepta || ingreso.Codigo == "respuestaInvalida"), $"login expiry {nombre}: {(acepta ? "accepted" : "rejected")}");
}
calls = fake.Calls;
using (var otherScope = provider.CreateScope())
    Check(!otherScope.ServiceProvider.GetRequiredService<ISesionCliente>().Estado.Autenticada, "isolated DI scopes");

// Administrator reuses the same scoped service; no second login implementation.
var adminTransport = new FakeHandler();
using (var adminProvider = Provider(adminTransport))
using (var adminScope = adminProvider.CreateScope())
{
    var admin = adminScope.ServiceProvider.GetRequiredService<ISesionCliente>();
    adminTransport.Reply = _ => Task.FromResult(Response(200, Success().Replace("pasajero", "administrador")));
    var login = await admin.IngresarAsync(Input());
    Check(login == new ResultadoAutenticacion(true, 200, "ingresoConfirmado", "Sesión confirmada por la API.") &&
        admin.Estado.Autenticada, "administrator existing login commits a valid scoped session");
    foreach (var (status, body, code, message) in new[] {
        (403, "", "denegado", "La API denegó el acceso a esta operación."),
        (503, "", "servidor", "El servicio no está disponible. Reintente más tarde."),
        (200, identity.Replace("pasajero", "administrador"), "autorizado", "Operación autorizada por la API.") })
    {
        adminTransport.Reply = _ => Task.FromResult(Response(status, body));
        var observed = await admin.ProbarAdministradorAsync();
        Check(observed == new ResultadoAutenticacion(status == 200, status, code, message) &&
            admin.Estado.Autenticada && !admin.Estado.Ocupada &&
            adminTransport.LastMethod == "GET" && adminTransport.LastPath == "/api/autenticacion/prueba-administrador" &&
            adminTransport.LastBearer == "Bearer " + token && adminTransport.LastBody == null,
            $"administrator probe exact request/result and session preserved for {status}");
    }
    adminTransport.Reply = _ => throw new HttpRequestException("private error");
    var offline = await admin.ProbarAdministradorAsync();
    Check(offline == new ResultadoAutenticacion(false, null, "red", "No se pudo contactar con la API. Revise la conexión y reintente.") &&
        admin.Estado.Autenticada && !admin.Estado.Ocupada, "administrator probe sanitized network failure keeps retry available");
    using (var isolated = adminProvider.CreateScope())
        Check(!isolated.ServiceProvider.GetRequiredService<ISesionCliente>().Estado.Autenticada, "administrator session isolated from another circuit");
    adminTransport.Reply = _ => Task.FromResult(Response(204));
    var logout = await admin.SalirAsync();
    Check(logout == new ResultadoAutenticacion(true, 204, "salidaConfirmada", "Sesión cerrada.") &&
        !admin.Estado.Autenticada && adminTransport.LastMethod == "POST" &&
        adminTransport.LastPath == "/api/autenticacion/salida" && adminTransport.LastBearer == "Bearer " + token,
        "administrator confirmed logout clears only its circuit");
    var beforeCalls = adminTransport.Calls;
    var afterLogout = await admin.ProbarAdministradorAsync();
    Check(afterLogout == new ResultadoAutenticacion(false, null, "sesionInvalida", "La sesión local no es válida o venció. Ingrese nuevamente.") &&
        !admin.Estado.Autenticada && adminTransport.Calls == beforeCalls, "administrator operation after logout sends no request");
}

// Passenger location requests reuse the scoped session with a role-neutral 403 text.
var locTransport = new FakeHandler();
using (var locProvider = Provider(locTransport))
using (var locScope = locProvider.CreateScope())
{
    var loc = locScope.ServiceProvider.GetRequiredService<ISesionCliente>();
    var noSession = await loc.SolicitarAutenticadaAsync(HttpMethod.Get, "api/ubicacion/servicios");
    Check(!noSession.Exito && locTransport.Calls == 0, "authenticated request without session sends nothing");
    locTransport.Reply = _ => Task.FromResult(Response(200, Success()));
    await loc.IngresarAsync(Input());
    locTransport.Reply = _ => Task.FromResult(Response(200, "[]"));
    var ok = await loc.SolicitarAutenticadaAsync(HttpMethod.Get, "api/ubicacion/servicios");
    Check(ok.Exito && ok.Contenido == "[]" && locTransport.LastMethod == "GET" && locTransport.LastPath == "/api/ubicacion/servicios"
        && locTransport.LastBearer == "Bearer " + token, "location request sends bearer to the exact route");
    locTransport.Reply = _ => Task.FromResult(Response(403));
    var denied = await loc.SolicitarAutenticadaAsync(HttpMethod.Get, "api/ubicacion/servicios");
    Check(!denied.Exito && denied.EstadoHttp == 403 && !denied.Mensaje.Contains("administrador") && loc.Estado.Autenticada, "403 text is role-neutral and keeps session");
    locTransport.Reply = _ => Task.FromResult(Response(404));
    var missing = await loc.SolicitarAutenticadaAsync(HttpMethod.Get, "api/ubicacion/servicios/x");
    Check(!missing.Exito && missing.EstadoHttp == 404 && loc.Estado.Autenticada, "404 keeps session");
    locTransport.Reply = _ => Task.FromResult(Response(401));
    var expired = await loc.SolicitarAutenticadaAsync(HttpMethod.Get, "api/ubicacion/servicios");
    Check(!expired.Exito && expired.EstadoHttp == 401 && !loc.Estado.Autenticada, "401 discards the local session");
}

foreach (var url in new string?[] { null, "", "http://api.example.invalid", "https://user:pass@api.example.invalid", "https://api.example.invalid/?q=1", "https://api.example.invalid/#x", "not a url" })
{
    var transport = new FakeHandler();
    using var p = Provider(transport, url);
    using var s = p.CreateScope();
    var client = s.ServiceProvider.GetRequiredService<ISesionCliente>();
    var r = await client.IngresarAsync(Input());
    Check(!r.Exito && r.Codigo == "configuracion" && r.Mensaje.Contains("Api:BaseUrl") && transport.Calls == 0, "unsafe/missing URL fails before transport");
}
fake.Reply = _ => Task.FromResult(Response(200, Success()));
result = await service.IngresarAsync(new());
Check(!result.Exito && result.Codigo == "validacion" && fake.Calls == calls, "DataAnnotations before request");
foreach (int status in new[] { 400, 401, 403, 503, 500, 302, 204 })
{
    fake.Reply = _ => Task.FromResult(Response(status, status == 400 ? "{\"errors\":{\"Correo\":[\"El correo no es válido.\"]}}" : "{}"));
    result = await service.IngresarAsync(Input());
    Check(!result.Exito && result.EstadoHttp == status && !service.Estado.Autenticada, $"login status {status} no false success");
    if (status == 401) Check(result.Mensaje == "No se pudo ingresar con las credenciales proporcionadas.", "generic exact credential rejection");
    if (status == 400) Check(result.Codigo == "validacion" && result.Mensaje == "El correo no es válido.", "recognized validation only");
}
foreach (var body in new[] { "null", "{}", "not-json", Success().Replace(token, "bad"), Success().Replace("pasajero", "unknown"), Success().Replace("\"pasajero\"", "0"), Success().Replace("\"pasajero\"", "null"), Success().Replace("Z\"", "+00:00\""), Success().Replace("2030", "2000") })
{
    fake.Reply = _ => Task.FromResult(Response(200, body));
    result = await service.IngresarAsync(Input());
    Check(!result.Exito && !service.Estado.Autenticada, "invalid response shape/token/rol/UTC/expiry rejected");
}
foreach (string malformed in new[] { "aaa.bbb", "aaa.bbb.ccc.ddd", "aaa..ccc", ".bbb.ccc", "aaa.bbb.", "aaa.bbb.ccc=", "aaa.bb=.ccc", "aaa. bbb.ccc", "aaa.bbb.ccc\\n", "aaa.b+b.ccc", "aaa.b/b.ccc", "aaa.bbb.cñc", id, "aaa.bbb." + new string('c', 4096) })
{
    fake.Reply = _ => Task.FromResult(Response(200, Success().Replace(token, malformed)));
    result = await service.IngresarAsync(Input());
    Check(!result.Exito && result.Codigo == "respuestaInvalida" && !service.Estado.Autenticada, $"malformed JWT rejected: {(malformed.Length > 20 ? malformed[..20] + "..." : malformed)}");
}
string maxJwt = "aaa.bbb." + new string('c', 4096 - 8);
fake.Reply = _ => Task.FromResult(Response(200, Success().Replace(token, maxJwt)));
result = await service.IngresarAsync(Input());
Check(result.Exito && service.Estado.Autenticada, "JWT at the 4096-char bound accepted");
fake.Reply = _ => Task.FromResult(Response(204));
await service.SalirAsync();
Check(!service.Estado.Autenticada, "session cleared after bound test");
foreach (bool timeout in new[] { false, true })
{
    fake.Reply = _ => timeout ? throw new TaskCanceledException() : throw new HttpRequestException();
    result = await service.IngresarAsync(Input());
    Check(!result.Exito && result.EstadoHttp == null && !service.Estado.Autenticada, "network/timeout no success");
}
fake.Reply = _ => Task.FromResult(Response(200, Success()));
await service.IngresarAsync(Input());
fake.Reply = _ => Task.FromResult(Response(401));
result = await service.ConsultarIdentidadAsync();
Check(!result.Exito && result.EstadoHttp == 401 && !service.Estado.Autenticada && result.Codigo == "sesionInvalida", "authenticated 401 clears invalid session");
var pending = new TaskCompletionSource<HttpResponseMessage>();
fake.Reply = _ => pending.Task;
var first = service.IngresarAsync(Input());
Check(service.Estado.Ocupada, "busy visible during request");
calls = fake.Calls;
result = await service.IngresarAsync(Input());
Check(!result.Exito && result.Codigo == "ocupado" && fake.Calls == calls, "duplicate submission suppressed");
service.Descartar();
pending.SetResult(Response(200, Success()));
result = await first;
Check(!result.Exito && !service.Estado.Autenticada && !service.Estado.Ocupada, "late response cannot resurrect discarded session");
fake.Reply = _ => Task.FromResult(Response(200, Success()));
result = await service.IngresarAsync(Input());
Check(result.Exito, "retry after discarded operation");
calls = fake.Calls;
result = await service.IngresarAsync(Input());
Check(!result.Exito && service.Estado.Autenticada && fake.Calls == calls, "rejected replacement preserves current session");
using (var otherScope = provider.CreateScope())
    Check(!otherScope.ServiceProvider.GetRequiredService<ISesionCliente>().Estado.Autenticada, "active credential never shared between scopes");
fake.Reply = _ => Task.FromResult(Response(200, "{}"));
result = await service.SalirAsync();
Check(!result.Exito && service.Estado.Autenticada && result.Mensaje.Contains("no confirmada"), "logout requires exact 204");
foreach (var body in new[] { Success().Replace("pasajero", "Pasajero"), Success().Replace("[\"pasajero\"]", "[]") })
{
    service.Descartar();
    fake.Reply = _ => Task.FromResult(Response(200, body));
    result = await service.IngresarAsync(Input());
    Check(result.Exito, "no invented role cardinality/casing policy");
}
foreach (int status in new[] { 400, 403, 500, 503, 302, 200 })
{
    fake.Reply = _ => Task.FromResult(Response(status, "{\"errors\":{\"Correo\":[\"untrusted detail\"]}}"));
    result = await service.SalirAsync();
    Check(!result.Exito && result.EstadoHttp == status && service.Estado.Autenticada && result.Mensaje.Contains("no confirmada") && !result.Mensaje.Contains("untrusted"), $"logout {status} uncertainty and unchanged session");
}
fake.Reply = _ => Task.FromResult(Response(200, "{}"));
result = await service.ConsultarIdentidadAsync();
Check(!result.Exito && service.Estado.Autenticada, "invalid authenticated body preserves session");
fake.Reply = _ => Task.FromResult(Response(200, identity));
result = await service.ConsultarIdentidadAsync();
Check(result.Exito && fake.LastPath == "/api/autenticacion/identidad" && fake.LastBearer == "Bearer " + token, "identity typed consumer and per-request bearer");
var clock = (TestClock)provider.GetRequiredService<TimeProvider>();
clock.Now = clock.Now.AddDays(1);
calls = fake.Calls;
result = await service.ProbarPasajeroAsync();
Check(!result.Exito && !service.Estado.Autenticada && fake.Calls == calls, "exact local expiry boundary forbids bearer request");
clock.Now = clock.Now.AddDays(-1);
foreach (string body in new[] { Success().Replace("2030-01-02", "2030-01-01"), Success().Replace("2030-01-02", "2030-01-09"), Success().Replace(token, id), Success().Replace("\"pasajero\"", "\"0\""), Success().Replace("\"pasajero\"", "[\"pasajero\"]"), Success().Replace("\"rol\":\"pasajero\"", "\"roles\":[\"pasajero\"]"), "{\"rol\":\"pasajero\"}" })
{
    fake.Reply = _ => Task.FromResult(Response(200, body));
    result = await service.IngresarAsync(Input());
    Check(!result.Exito && !service.Estado.Autenticada, "boundary/noncanonical/missing shape rejects session");
}
fake.Reply = _ => Task.FromResult(Response(200, Success()));
await service.IngresarAsync(Input());
var lateLogout = new TaskCompletionSource<HttpResponseMessage>();
fake.Reply = _ => lateLogout.Task;
var leaving = service.SalirAsync();
service.Descartar();
lateLogout.SetResult(Response(204));
result = await leaving;
Check(!result.Exito && !service.Estado.Autenticada, "discard during logout does not misreport confirmation");
// W1: composición real en memoria; sin servidor, TLS, variables de entorno ni puertos HTTPS.
async Task<(DefaultHttpContext Context, int NextCalls, string Body)> FirstHop(string scheme, string method, string path, bool guard = true)
{
    var context = new DefaultHttpContext();
    context.Request.Scheme = scheme;
    context.Request.Method = method;
    context.Request.Path = path;
    context.Request.Host = new HostString("localhost", 5025);
    using var body = new MemoryStream();
    context.Response.Body = body;
    int nextCalls = 0;
    RequestDelegate formSink = async ctx =>
    {
        nextCalls++;
        ctx.Response.ContentType = "text/html; charset=utf-8";
        await ctx.Response.WriteAsync("<form><input type=\"password\"></form>");
    };
    var addresses = new ServerAddressesFeature();
    addresses.Addresses.Add("http://localhost:5025");
    var redirect = new HttpsRedirectionMiddleware(formSink, Options.Create(new HttpsRedirectionOptions()),
        new ConfigurationBuilder().Build(), NullLoggerFactory.Instance, addresses);
    RequestDelegate pipeline = guard ? new LimiteIngresoHttps(redirect.Invoke).InvokeAsync : redirect.Invoke;
    await pipeline(context);
    body.Position = 0;
    string text = await new StreamReader(body).ReadToEndAsync();
    return (context, nextCalls, text);
}
var baselineHttp = await FirstHop("http", "GET", "/ingreso", guard: false);
Check(baselineHttp.NextCalls == 1 && baselineHttp.Context.Response.StatusCode == 200 && baselineHttp.Body.Contains("<form>"),
    "W1 baseline framework redirection without HTTPS port reaches form sink");
var httpGuardBody = (await FirstHop("http", "GET", "/ingreso")).Body;
foreach (var (method, path) in new[] { ("GET", "/ingreso"), ("POST", "/ingreso"), ("GET", "/InGrEsO/"), ("POST", "/INGRESO/continuacion") })
{
    var observed = await FirstHop("http", method, path);
    Check(observed.Context.Response.StatusCode == 400
        && observed.Context.Response.ContentType == "text/plain; charset=utf-8"
        && observed.Context.Response.Headers.CacheControl == "no-store"
        && !observed.Context.Response.Headers.ContainsKey("Location")
        && observed.Body == httpGuardBody
        && observed.NextCalls == 0,
        $"W1 HTTP {method} {path} rejects exactly without form processing");
}
var secureIngreso = await FirstHop("https", "GET", "/ingreso");
Check(secureIngreso.NextCalls == 1 && secureIngreso.Context.Response.StatusCode == 200 && secureIngreso.Body.Contains("<form>"),
    "W1 HTTPS ingreso continues exactly once");
foreach (var path in new[] { "/_blazor", "/_blazor/negotiate" })
{
    var observed = await FirstHop("http", "POST", path);
    Check(observed.Context.Response.StatusCode == 400
        && observed.Context.Response.ContentType == "text/plain; charset=utf-8"
        && observed.Context.Response.Headers.CacheControl == "no-store"
        && observed.Body == httpGuardBody
        && observed.NextCalls == 0,
        $"W1 HTTP circuit {path} rejects before next (status {observed.Context.Response.StatusCode}, next {observed.NextCalls})");
    var secure = await FirstHop("https", "POST", path);
    Check(secure.Context.Response.StatusCode == 200 && secure.NextCalls == 1 && secure.Body.Contains("<form>"),
        $"W1 HTTPS circuit {path} continues exactly once");
}
foreach (var path in new[] { "/", "/counter", "/weather", "/_blazorish", "/_blazorish/negotiate", "/ingresos", "/ingresoextra" })
{
    var observed = await FirstHop("http", "GET", path);
    Check(observed.NextCalls == 1 && observed.Context.Response.StatusCode == 200 && observed.Body.Contains("<form>"),
        $"W1 sibling HTTP {path} preserves forwarding without HTTPS port");
}
// Fixture independiente de Git: solo busca la ruta pública concreta desde el bin del test.
var ancestor = new DirectoryInfo(AppContext.BaseDirectory);
const string webProgram = "src/Web/Web-App/Web-App/Program.cs";
while (ancestor != null && !File.Exists(Path.Combine(ancestor.FullName, webProgram))) ancestor = ancestor.Parent;
string source = ancestor == null ? "" : File.ReadAllText(Path.Combine(ancestor.FullName, webProgram));
int guardIndex = source.IndexOf("app.UseMiddleware<LimiteIngresoHttps>();", StringComparison.Ordinal);
int redirectIndex = source.IndexOf("app.UseHttpsRedirection();", StringComparison.Ordinal);
int razorIndex = source.IndexOf("app.MapRazorComponents<App>()", StringComparison.Ordinal);
Check(guardIndex >= 0 && guardIndex < redirectIndex && redirectIndex < razorIndex,
    "W1 structural Program registration puts guard before redirection and Razor (not network proof)");
string loginPage = ancestor == null ? "" : File.ReadAllText(Path.Combine(ancestor.FullName, "src/Web/Web-App/Web-App/Components/Pages/Login.razor"));
Check(loginPage.Contains("@onclick=\"ProbarAdministradorAsync\"") &&
    loginPage.Contains("Comprobar acceso de administrador") &&
    loginPage.Contains("Sesion.ProbarAdministradorAsync()") &&
    loginPage.Contains("Consultando permiso en la API…"),
    "administrator action wired with progress feedback (structural, not rendered UI)");
string appShell = ancestor == null ? "" : File.ReadAllText(Path.Combine(ancestor.FullName, "src/Web/Web-App/Web-App/Components/App.razor"));
Check(appShell.Contains("<Routes @rendermode=\"InteractiveServer\" />") && appShell.Contains("<HeadOutlet @rendermode=\"InteractiveServer\" />")
    && !loginPage.Contains("@rendermode InteractiveServer"),
    "interactive routing is global and login shares the scoped circuit (source check)");
string adminPage = ancestor == null ? "" : File.ReadAllText(Path.Combine(ancestor.FullName, "src/Web/Web-App/Web-App/Components/Pages/Admin/AdministracionOperativa.razor"));
Check(adminPage.Contains("Eliminar pendiente") && adminPage.Contains("Confirmar") && adminPage.Contains("Cancelar")
    && adminPage.Contains("ConfirmarEliminarAsync") && adminPage.Contains("CancelarEliminar")
    && adminPage.Contains("disabled=\"@Ocupado\"") && adminPage.Contains("_eliminacionPendiente")
    && adminPage.Contains("SolicitarEliminarParada") && adminPage.Contains("SolicitarEliminarTramo")
    && adminPage.Contains("SolicitarEliminarServicio") && adminPage.Contains("SolicitarEliminarTarifa")
    && adminPage.Contains("Cliente.EliminarAsync(pending.Tipo, pending.Id)")
    && adminPage.IndexOf("SolicitarEliminar(string tipo", StringComparison.Ordinal) < adminPage.IndexOf("ConfirmarEliminarAsync()", StringComparison.Ordinal),
    "all delete flows require typed confirm/cancel before request (source check)");
// MVP-003-02: public itinerary search client (no bearer, typed contract, user-facing states).
var searchFake = new FakeHandler();
var searchServices = new ServiceCollection();
searchServices.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Api:BaseUrl"] = "https://api.example.invalid/" }).Build());
searchServices.AddHttpClient("Autenticacion").ConfigurePrimaryHttpMessageHandler(() => searchFake);
searchServices.AddScoped<Web_App.Services.Operational.BusquedaItinerariosCliente>();
using (var searchProvider = searchServices.BuildServiceProvider())
{
    var search = searchProvider.GetRequiredService<Web_App.Services.Operational.BusquedaItinerariosCliente>();
    const string itinerary = "[{\"salida\":\"2031-05-12T08:00:00\",\"llegada\":\"2031-05-12T10:00:00\",\"precioTotal\":350.00," +
        "\"transbordo\":{\"parada\":{\"id\":\"r\",\"nombre\":\"Radial de Conchillas\"},\"minutos\":15},\"tramos\":[" +
        "{\"orden\":1,\"servicioId\":\"s1\",\"tramoId\":\"t1\",\"origen\":{\"id\":\"o\",\"nombre\":\"Ombúes\"},\"destino\":{\"id\":\"r\",\"nombre\":\"Radial de Conchillas\"},\"salida\":\"2031-05-12T08:00:00\",\"llegada\":\"2031-05-12T08:30:00\",\"importe\":100.00,\"politicaAsiento\":\"sinAsiento\"}," +
        "{\"orden\":2,\"servicioId\":\"s2\",\"tramoId\":\"t2\",\"origen\":{\"id\":\"r\",\"nombre\":\"Radial de Conchillas\"},\"destino\":{\"id\":\"c\",\"nombre\":\"Colonia\"},\"salida\":\"2031-05-12T08:45:00\",\"llegada\":\"2031-05-12T10:00:00\",\"importe\":250.00,\"politicaAsiento\":\"asignacionAutomatica\"}]}]";
    searchFake.Reply = _ => Task.FromResult(Response(200, itinerary));
    var found = await search.BuscarAsync("o id", "c", new DateOnly(2031, 5, 12));
    Check(searchFake.LastMethod == "GET" && searchFake.LastPath == "/api/itinerarios" && searchFake.LastBearer == null &&
        searchFake.LastQuery == "?origenId=o%20id&destinoId=c&fecha=2031-05-12", "itinerary search sends an anonymous GET with escaped ids and ISO date");
    Check(found.Error == null && found.Items.Count == 1 && found.Items[0].PrecioTotal == 350.00m && found.Items[0].Transbordo?.Minutos == 15 &&
        found.Items[0].Tramos.Select(t => t.PoliticaAsiento).SequenceEqual([Web_App.Models.Operational.PoliticaAsiento.SinAsiento, Web_App.Models.Operational.PoliticaAsiento.AsignacionAutomatica]) &&
        found.Items[0].Tramos[1].Destino.Nombre == "Colonia", "itinerary contract deserializes legs, transfer, total and seat policies");
    searchFake.Reply = _ => Task.FromResult(Response(200, "[]"));
    found = await search.BuscarAsync("o", "c", new DateOnly(2031, 5, 13));
    Check(found.Error == null && found.Items.Count == 0, "empty search result is not an error");
    searchFake.Reply = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("El origen y el destino deben ser paradas distintas.") });
    found = await search.BuscarAsync("o", "o", new DateOnly(2031, 5, 12));
    Check(found.Error == "El origen y el destino deben ser paradas distintas." && found.Items.Count == 0, "400 shows the API validation message");
    searchFake.Reply = _ => Task.FromResult(Response(404));
    found = await search.BuscarAsync("x", "c", new DateOnly(2031, 5, 12));
    Check(found.Error == Web_App.Services.Operational.BusquedaItinerariosCliente.ErrorParadaInexistente, "404 asks to refresh the stop list");
    searchFake.Reply = _ => Task.FromResult(Response(500, "internal detail"));
    found = await search.BuscarAsync("o", "c", new DateOnly(2031, 5, 12));
    Check(found.Error == Web_App.Services.Operational.BusquedaItinerariosCliente.ErrorServidor && !found.Error.Contains("internal"), "server error is sanitized and retryable");
    searchFake.Reply = _ => throw new HttpRequestException("fictitious private detail");
    var stops = await search.ListarParadasAsync();
    Check(stops.Error == Web_App.Services.Operational.BusquedaItinerariosCliente.ErrorConexion && stops.Items.Count == 0 &&
        searchFake.LastPath == "/api/paradas" && searchFake.LastBearer == null, "stop list network failure is reported for retry");
}

string locationPage = ancestor == null ? "" : File.ReadAllText(Path.Combine(ancestor.FullName, "src/Web/Web-App/Web-App/Components/Pages/Pasajero/UbicacionServicio.razor"));
Check(locationPage.Contains("@page \"/pasajero/ubicacion\"") && locationPage.Contains("href=\"/ingreso\"") && locationPage.Contains("Reintentar")
    && locationPage.Contains("Actualizar") && locationPage.Contains("desactualizada") && locationPage.Contains("d.LlegadaAproximada is { } llegada"),
    "passenger location page states session, retry, stale and arrival (source check)");
Check(System.Text.RegularExpressions.Regex.IsMatch(locationPage, @"@if \(d\.DatosFicticios\) \{ <p><small>[^<]+</small></p> \}")
    && locationPage.Contains("@d.Parametros.PeriodicidadSegundos") && locationPage.Contains("@d.Parametros.UmbralDesactualizacionSegundos")
    && locationPage.Contains("@d.Parametros.VelocidadPromedioKmH") && locationPage.Contains("@d.Parametros.ToleranciaDemoraMinutos"),
    "passenger location page shows the sample-data notice only when the API flags it and lists the calculation parameters (source check)");
Check(!locationPage.Contains("Datos ficticios y aproximados") && !locationPage.Contains("académicos"),
    "passenger location page uses neutral Spanish wording (source check)");

// Roles de la sesión: se exponen tras ingresar y se vacían al salir (solo en memoria; la API autoriza cada operación).
using (var rolesProvider = Provider(new FakeHandler { Reply = _ => Task.FromResult(Response(200, Success())) }))
using (var rolesScope = rolesProvider.CreateScope())
{
    var roles = rolesScope.ServiceProvider.GetRequiredService<ISesionCliente>();
    Check(roles.Estado.Rol == null && !roles.Estado.EsPasajero && !roles.Estado.EsAdministrador, "anonymous session exposes no role");
    await roles.IngresarAsync(Input());
    Check(roles.Estado.Rol == RolIngreso.Pasajero && roles.Estado.EsPasajero && !roles.Estado.EsAdministrador, "passenger login exposes only the passenger role");
    roles.Descartar();
    Check(roles.Estado.Rol == null && !roles.Estado.EsPasajero, "discarding the session clears the role");
}
var adminRolesHandler = new FakeHandler { Reply = _ => Task.FromResult(Response(200, Success().Replace("pasajero", "administrador"))) };
using (var adminRolesProvider = Provider(adminRolesHandler))
using (var adminRolesScope = adminRolesProvider.CreateScope())
{
    var roles = adminRolesScope.ServiceProvider.GetRequiredService<ISesionCliente>();
    await roles.IngresarAsync(Input());
    Check(roles.Estado.Rol == RolIngreso.Administrador && roles.Estado.EsAdministrador && !roles.Estado.EsPasajero, "administrator login exposes only the administrator role");
    adminRolesHandler.Reply = _ => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NoContent));
    await roles.SalirAsync();
    Check(!roles.Estado.Autenticada && roles.Estado.Rol == null && !roles.Estado.EsAdministrador, "confirmed logout clears the role");
}

string navSource = ancestor == null ? "" : File.ReadAllText(Path.Combine(ancestor.FullName, "src/Web/Web-App/Web-App/Components/Layout/NavMenu.razor"));
var passengerLinks = System.Text.RegularExpressions.Regex.Match(navSource, @"@if \(EsPasajero\)\s*\{(?<links>[^}]*)\}");
var adminLinks = System.Text.RegularExpressions.Regex.Match(navSource, @"@if \(EsAdministrador\)\s*\{(?<links>[^}]*)\}");
Check(passengerLinks.Success && passengerLinks.Groups["links"].Value.Contains("href=\"pasajero/ubicacion\"")
    && adminLinks.Success && adminLinks.Groups["links"].Value.Contains("href=\"admin/operativa\"") && adminLinks.Groups["links"].Value.Contains("href=\"admin/catalogo\"")
    && System.Text.RegularExpressions.Regex.Matches(navSource, "href=\"(pasajero/ubicacion|admin/operativa|admin/catalogo)\"").Count == 3,
    "menu shows the location link only to passengers and the admin links only to administrators (source check)");

string ValidationSource(string relative) => ancestor == null || !File.Exists(Path.Combine(ancestor.FullName, "src/Web/Web-App/Web-App", relative))
    ? "" : File.ReadAllText(Path.Combine(ancestor.FullName, "src/Web/Web-App/Web-App", relative));
string summarySource = ValidationSource("Components/Ui/ResumenValidacion.razor");
Check(System.Text.RegularExpressions.Regex.IsMatch(summarySource, @"<div[^>]*role=""alert""[^>]*>\s*<ValidationSummary />\s*</div>"),
    "validation summary sits inside a persistent alert region (source check)");
foreach (var page in new[] { "Components/Pages/Login.razor", "Components/Pages/Admin/AdministracionOperativa.razor" })
{
    var pageSource = ValidationSource(page);
    var forms = System.Text.RegularExpressions.Regex.Matches(pageSource, "<EditForm").Count;
    Check(forms > 0 && System.Text.RegularExpressions.Regex.Matches(pageSource, "<ResumenValidacion />").Count == forms
        && !pageSource.Contains("<ValidationSummary") && !pageSource.Contains("role=\"alert\""),
        $"{page} announces each form's errors once through the alert summary (source check)");
}
string searchSource = ValidationSource("Components/Pages/BuscarItinerario.razor");
Check(System.Text.RegularExpressions.Regex.Matches(searchSource, @"<div role=""alert"">\s*<ValidationMessage").Count == 2
    && System.Text.RegularExpressions.Regex.IsMatch(searchSource, @"<div role=""alert"">\s*<ValidationMessage For=""\(\) => Form\.DestinoId"" />\s*@if \(ParadasIguales\)")
    && !searchSource.Contains("ValidationSummary"),
    "itinerary search announces each field error, including equal stops, from persistent alert regions (source check)");

var tariffForm = typeof(Web_App.Components.Pages.Admin.AdministracionOperativa)
    .GetNestedType("FormularioTarifa", System.Reflection.BindingFlags.NonPublic);
var originalCulture = System.Globalization.CultureInfo.CurrentCulture;
var originalUiCulture = System.Globalization.CultureInfo.CurrentUICulture;
try
{
    foreach (var cultureName in new[] { "es-UY", "en-US" })
    {
        var culture = System.Globalization.CultureInfo.GetCultureInfo(cultureName);
        System.Globalization.CultureInfo.CurrentCulture = culture;
        System.Globalization.CultureInfo.CurrentUICulture = culture;
        foreach (var (amount, valid) in new[] { (0m, true), (9999999999999999.99m, true), (-0.01m, false), (10000000000000000m, false) })
        {
            var form = tariffForm == null ? null : Activator.CreateInstance(tariffForm, nonPublic: true);
            if (form == null) { Check(false, "tariff form type is available"); break; }
            tariffForm!.GetProperty("TramoId")!.SetValue(form, "tramo-test");
            tariffForm.GetProperty("VigenteDesde")!.SetValue(form, new DateTime(2031, 1, 1));
            tariffForm.GetProperty("VigenteHasta")!.SetValue(form, new DateTime(2031, 12, 31));
            tariffForm.GetProperty("Importe")!.SetValue(form, amount);
            var results = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
            var ok = System.ComponentModel.DataAnnotations.Validator.TryValidateObject(form,
                new System.ComponentModel.DataAnnotations.ValidationContext(form), results, validateAllProperties: true);
            Check(ok == valid && (valid ? results.Count == 0 : results.Count == 1
                    && results[0].ErrorMessage == "Ingresá un importe válido, de 0 o más."
                    && results[0].MemberNames.SequenceEqual(["Importe"])),
                $"tariff amount {amount} under {cultureName} is {(valid ? "accepted" : "rejected with the Spanish message")}");
        }
    }
}
finally
{
    System.Globalization.CultureInfo.CurrentCulture = originalCulture;
    System.Globalization.CultureInfo.CurrentUICulture = originalUiCulture;
}
string WebSource(string relative) => ancestor == null ? "" : File.ReadAllText(Path.Combine(ancestor.FullName, "src/Web/Web-App/Web-App", relative));
string layoutSource = WebSource("Components/Layout/MainLayout.razor");
Check(layoutSource.Contains("@onclick=\"IrAlContenidoAsync\"") && layoutSource.Contains("contenido.FocusAsync()") && layoutSource.Contains("@ref=\"contenido\""),
    "skip link moves focus to main#contenido (source check)");
string sessionSource = WebSource("Services/Authentication/SesionCliente.cs");
Check(sessionSource.Contains("client.MaxResponseContentBufferSize = LimiteRespuestaListados"),
    "authenticated list requests raise the 64 KB auth buffer (source check)");
string adminSource = WebSource("Components/Pages/Admin/AdministracionOperativa.razor");
Check(adminSource.Contains("HayError ? TipoAviso.Error : TipoAviso.Info"), "admin load failure uses the error alert (source check)");
// FIN-010-03 / S7: the services list is requested one local day at a time.
{
    var dayTransport = new FakeHandler();
    var dayServices = new ServiceCollection();
    dayServices.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Api:BaseUrl"] = "https://api.example.invalid/" }).Build());
    dayServices.AddLogging();
    dayServices.AddSingleton<TimeProvider>(new TestClock());
    dayServices.AddHttpClient("Autenticacion").ConfigurePrimaryHttpMessageHandler(() => dayTransport);
    dayServices.AddScoped<ISesionCliente, SesionCliente>();
    dayServices.AddScoped<Web_App.Services.Operational.AdministracionOperativaCliente>();
    using var dayProvider = dayServices.BuildServiceProvider();
    using var dayScope = dayProvider.CreateScope();
    dayTransport.Reply = _ => Task.FromResult(Response(200, Success().Replace("pasajero", "administrador")));
    await dayScope.ServiceProvider.GetRequiredService<ISesionCliente>().IngresarAsync(Input());
    var dayClient = dayScope.ServiceProvider.GetRequiredService<Web_App.Services.Operational.AdministracionOperativaCliente>();
    dayTransport.Reply = _ => Task.FromResult(Response(200, "[{\"id\":\"SE-1\",\"tramoId\":\"TR-1\",\"salida\":\"2026-11-16T08:00:00\",\"llegada\":\"2026-11-16T09:00:00\",\"capacidad\":30,\"politicaAsiento\":\"sinAsiento\"}]"));
    var (dayItems, dayError) = await dayClient.ListarServiciosAsync(new DateOnly(2026, 11, 16));
    Check(dayError == null && dayItems.Count == 1 && dayTransport.LastMethod == "GET" && dayTransport.LastPath == "/api/administracion/servicios"
        && dayTransport.LastQuery == "?fecha=2026-11-16" && dayTransport.LastBearer == "Bearer " + token,
        "admin services list requests one invariant yyyy-MM-dd day with the administrator bearer");
    dayTransport.Reply = _ => Task.FromResult(Response(400, "\"La fecha debe tener el formato yyyy-MM-dd.\""));
    var (_, rejectedDay) = await dayClient.ListarServiciosAsync(new DateOnly(2026, 11, 16));
    Check(rejectedDay != null, "admin services list surfaces an API rejection as an error");
}
string adminPageDay = WebSource("Components/Pages/Admin/AdministracionOperativa.razor");
// FIN-040: la confirmación de eliminar vive dentro de cada sección, no solo al final de la página.
foreach (var (sec, next, tipo) in new[] { ("titulo-paradas", "titulo-tramos", "paradas"), ("titulo-tramos", "titulo-servicios", "tramos"), ("titulo-servicios", "titulo-tarifas", "servicios"), ("titulo-tarifas", "@code", "tarifas") })
{
    int a = adminPageDay.IndexOf($"id=\"{sec}\"", StringComparison.Ordinal);
    int b = adminPageDay.IndexOf(next == "@code" ? next : $"id=\"{next}\"", a, StringComparison.Ordinal);
    Check(a >= 0 && b > a && adminPageDay[a..b].Contains($"@ConfirmacionEliminar(\"{tipo}\")"), $"admin {tipo} section renders its delete confirmation inline");
}
Check(adminPageDay.Contains("pendiente.Tipo == tipo") && adminPageDay.Contains("@ConfirmacionEliminar(\"paradas\")"), "admin delete confirmation is filtered by pending type");
Check(adminPageDay.Contains("<label for=\"servicios-fecha\">Fecha</label>") && adminPageDay.Contains("type=\"date\"")
    && adminPageDay.Contains("@onchange=\"CambiarFechaServiciosAsync\"") && adminPageDay.Contains("Cliente.ListarServiciosAsync(FechaServicios)")
    && adminPageDay.Contains("@inject TimeProvider Reloj") && adminPageDay.Contains("Reloj.GetLocalNow()")
    && adminPageDay.Contains("No hay servicios el @FechaServicios.ToString(\"dd/MM/yyyy\"")
    && adminPageDay.Contains("CargandoServicios") && adminPageDay.Contains("ErrorServicios")
    && adminPageDay.Contains("FechaServicios = DateOnly.FromDateTime(salidaGuardada)"),
    "admin services section: «Fecha» input (default today), loading/empty/error states, reload on change, shows saved service's day (source check)");
// FIN-017 S10: the passenger location list asks the API for one page of today's services.
{
    var pageTransport = new FakeHandler();
    var pageServices = new ServiceCollection();
    pageServices.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Api:BaseUrl"] = "https://api.example.invalid/" }).Build());
    pageServices.AddLogging();
    pageServices.AddSingleton<TimeProvider>(new TestClock());
    pageServices.AddHttpClient("Autenticacion").ConfigurePrimaryHttpMessageHandler(() => pageTransport);
    pageServices.AddScoped<ISesionCliente, SesionCliente>();
    pageServices.AddScoped<Web_App.Services.Location.UbicacionPasajeroCliente>();
    using var pageProvider = pageServices.BuildServiceProvider();
    using var pageScope = pageProvider.CreateScope();
    pageTransport.Reply = _ => Task.FromResult(Response(200, Success()));
    await pageScope.ServiceProvider.GetRequiredService<ISesionCliente>().IngresarAsync(Input());
    var pageClient = pageScope.ServiceProvider.GetRequiredService<Web_App.Services.Location.UbicacionPasajeroCliente>();
    pageTransport.Reply = _ => Task.FromResult(Response(200, "{\"items\":[{\"id\":\"SV-1\",\"origen\":\"Radial\",\"destino\":\"Colonia\",\"salida\":\"2026-11-16T08:45:00\",\"llegada\":\"2026-11-16T10:00:00\"}],\"total\":11,\"pagina\":2,\"tamano\":10}"));
    var (page, pageStatus, pageError) = await pageClient.ListarServiciosAsync(2, 10);
    Check(pageError == null && pageStatus == 200 && page is { Total: 11, Pagina: 2, Tamano: 10 } && page.Items.Count == 1 && page.Items[0].Id == "SV-1"
        && pageTransport.LastMethod == "GET" && pageTransport.LastPath == "/api/ubicacion/servicios" && pageTransport.LastQuery == "?pagina=2&tamano=10",
        "passenger location list requests ?pagina=&tamano= and reads items and total");
    pageTransport.Reply = _ => Task.FromResult(Response(200, "[]"));
    var (_, _, oldShape) = await pageClient.ListarServiciosAsync(1, 10);
    pageTransport.Reply = _ => Task.FromResult(Response(400, "\"La página debe ser 1 o mayor.\""));
    var (rejected, rejectedStatus, rejectedError) = await pageClient.ListarServiciosAsync(1, 10);
    Check(oldShape == "La respuesta de la API no es válida." && rejected == null && rejectedStatus == 400 && !string.IsNullOrEmpty(rejectedError),
        "passenger location list rejects a bare array and surfaces a 400 as an error");
}
string locationPagePager = WebSource("Components/Pages/Pasajero/UbicacionServicio.razor");
Check(locationPagePager.Contains("Cliente.ListarServiciosAsync(_pagina, TamanoPagina)") && locationPagePager.Contains(">Anterior</button>")
    && locationPagePager.Contains(">Siguiente</button>") && locationPagePager.Contains("disabled=\"@(Ocupado || !HayAnterior)\"")
    && locationPagePager.Contains("disabled=\"@(Ocupado || !HaySiguiente)\"") && locationPagePager.Contains("No hay servicios disponibles."),
    "passenger location page pages today's services with Anterior/Siguiente (source check)");
// FIN-008-03: MotivoApi es opt-in; Mensaje y Contenido de los llamadores existentes no cambian.
{
    var catTransport = new FakeHandler();
    var catServices = new ServiceCollection();
    catServices.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Api:BaseUrl"] = "https://api.example.invalid/" }).Build());
    catServices.AddLogging();
    catServices.AddSingleton<TimeProvider>(new TestClock());
    catServices.AddHttpClient("Autenticacion").ConfigurePrimaryHttpMessageHandler(() => catTransport);
    catServices.AddScoped<ISesionCliente, SesionCliente>();
    catServices.AddScoped<Web_App.Services.Operational.AdministracionOperativaCliente>();
    catServices.AddScoped<Web_App.Services.Catalogo.AdministracionCatalogoCliente>();
    using var catProvider = catServices.BuildServiceProvider();
    using var catScope = catProvider.CreateScope();
    var catSession = catScope.ServiceProvider.GetRequiredService<ISesionCliente>();
    catTransport.Reply = _ => Task.FromResult(Response(200, Success().Replace("pasajero", "administrador")));
    await catSession.IngresarAsync(Input());
    HttpResponseMessage Plain(int status, string body) => new((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "text/plain") };

    catTransport.Reply = _ => Task.FromResult(Plain(400, "  La clave es obligatoria.  "));
    var plain400 = await catSession.SolicitarAdministradorAsync(HttpMethod.Post, "api/administracion/paradas", "{}");
    Check(!plain400.Exito && plain400.EstadoHttp == 400 && plain400.Mensaje == "La API no pudo completar la operación." && plain400.Contenido == null
        && plain400.MotivoApi == "La clave es obligatoria.", "400 with a text body keeps the previous Mensaje/Contenido and adds the trimmed MotivoApi");
    catTransport.Reply = _ => Task.FromResult(Response(409, "\"Ya existe un bloque con la clave X.\""));
    var json409 = await catSession.SolicitarAdministradorAsync(HttpMethod.Post, "api/administracion/paradas", "{}");
    Check(json409.EstadoHttp == 409 && json409.Mensaje == "La API no pudo completar la operación." && json409.MotivoApi == "Ya existe un bloque con la clave X.",
        "409 with a JSON string body exposes MotivoApi");
    catTransport.Reply = _ => Task.FromResult(Plain(400, new string('x', 500)));
    var long400 = await catSession.SolicitarAdministradorAsync(HttpMethod.Post, "api/administracion/paradas", "{}");
    Check(long400.MotivoApi!.Length == 300, "MotivoApi is capped at 300 characters");
    foreach (var (status, body, media) in new[] { (400, "{\"errors\":{\"x\":[\"y\"]}}", "application/json"), (400, "", "text/plain"), (404, "no existe", "text/plain"),
        (500, "internal detail", "text/plain"), (403, "prohibido", "text/plain") })
    {
        catTransport.Reply = _ => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, media) });
        var other = await catSession.SolicitarAdministradorAsync(HttpMethod.Get, "api/administracion/paradas");
        Check(!other.Exito && other.MotivoApi == null && other.Contenido == null, $"MotivoApi stays null for {status} {media} body «{body}»");
    }
    catTransport.Reply = _ => Task.FromResult(Response(200, "[]"));
    Check((await catSession.SolicitarAdministradorAsync(HttpMethod.Get, "api/administracion/paradas")).MotivoApi == null, "successful responses carry no MotivoApi");
    // Llamador existente: AdministracionOperativaCliente sigue mostrando el mensaje fijo, no el cuerpo.
    var operativa = catScope.ServiceProvider.GetRequiredService<Web_App.Services.Operational.AdministracionOperativaCliente>();
    catTransport.Reply = _ => Task.FromResult(Plain(400, "detalle interno"));
    var (_, operativaError) = await operativa.ListarParadasAsync();
    Check(operativaError == "La API no pudo completar la operación.", "existing operational client still shows the fixed message for 400");

    var cat = catScope.ServiceProvider.GetRequiredService<Web_App.Services.Catalogo.AdministracionCatalogoCliente>();
    var bearer = "Bearer " + token;
    catTransport.Reply = _ => Task.FromResult(Response(200, "{\"bloques\":[{\"id\":\"b1\",\"clave\":\"INV\",\"nombre\":\"Invierno\",\"empresa\":\"Berruti\",\"vigenteDesde\":\"2026-06-01\",\"vigenteHasta\":null,\"fuenteUrl\":\"\",\"rutas\":[{\"id\":\"r1\",\"bloqueId\":\"b1\",\"clave\":\"R1\",\"familia\":\"F\",\"nombre\":\"Ruta\",\"paradas\":[{\"orden\":1,\"paradaId\":\"p1\",\"nombre\":\"A\"},{\"orden\":2,\"paradaId\":\"p2\",\"nombre\":\"B\"}],\"salidas\":[{\"id\":\"s1\",\"rutaId\":\"r1\",\"dias\":\"lunesAViernes\",\"codigos\":null,\"nota\":null,\"horas\":[{\"orden\":1,\"hora\":\"05:20:00\"},{\"orden\":2,\"hora\":\"06:00:00\"}],\"serviciosGenerados\":7}]}]}],\"feriados\":[{\"fecha\":\"2026-12-25\",\"nombre\":\"Navidad\"}],\"excepciones\":[{\"id\":\"e1\",\"bloqueId\":null,\"desde\":\"2026-12-24\",\"hasta\":\"2026-12-26\",\"tipo\":\"consultarAgencia\",\"motivo\":\"Fiestas\"}]}"));
    var (listado, listadoError) = await cat.ObtenerAsync();
    Check(listadoError == null && listado!.Bloques[0].Rutas[0].Salidas[0].ServiciosGenerados == 7 && listado.Bloques[0].Rutas[0].Salidas[0].Horas[1].Hora == new TimeOnly(6, 0)
        && listado.Excepciones[0].Tipo == Web_App.Models.Catalogo.TipoExcepcion.ConsultarAgencia && listado.Feriados[0].Fecha == new DateOnly(2026, 12, 25)
        && catTransport.LastMethod == "GET" && catTransport.LastPath == "/api/administracion/catalogo" && catTransport.LastBearer == bearer && catTransport.LastBody == null,
        "catalog client lists with GET, administrator bearer and typed contracts (serviciosGenerados, horas, enums)");

    catTransport.Reply = _ => Task.FromResult(Response(201, "{\"id\":\"b2\",\"clave\":\"N\",\"nombre\":\"N\",\"empresa\":\"E\",\"fuenteUrl\":\"\",\"rutas\":[]}"));
    var (creado, errorCrear) = await cat.CrearBloqueAsync(new() { Clave = "N", Nombre = "N", Empresa = "E" });
    Check(errorCrear == null && creado!.Id == "b2" && catTransport.LastMethod == "POST" && catTransport.LastPath == "/api/administracion/catalogo/bloques"
        && catTransport.LastBody!.Contains("\"clave\":\"N\""), "create bloque posts the camelCase body to /bloques and reads the 201 DTO");
    catTransport.Reply = _ => Task.FromResult(Response(200, "{\"id\":\"r1\",\"bloqueId\":\"b1\",\"clave\":\"R1\",\"familia\":\"F\",\"nombre\":\"Ruta\",\"paradas\":[],\"salidas\":[]}"));
    await cat.ActualizarRutaAsync("r 1", new() { BloqueId = "b1", Clave = "R1", Familia = "F", Nombre = "Ruta", ParadaIds = ["p2", "p1"] });
    Check(catTransport.LastMethod == "PUT" && catTransport.LastPath == "/api/administracion/catalogo/rutas/r%201" && catTransport.LastBody!.Contains("\"paradaIds\":[\"p2\",\"p1\"]"),
        "update ruta puts the ordered paradaIds to /rutas/{escaped id}");
    catTransport.Reply = _ => Task.FromResult(Response(200, "{\"id\":\"s1\",\"rutaId\":\"r1\",\"dias\":\"sabados\",\"horas\":[],\"serviciosGenerados\":0}"));
    var (salida, _) = await cat.ActualizarSalidaAsync("s1", new() { RutaId = "r1", Dias = Web_App.Models.Catalogo.DiasOperacion.DomingosYFeriados,
        Horas = [new() { Orden = 1, Hora = new TimeOnly(5, 20) }, new() { Orden = 3, Hora = new TimeOnly(6, 5) }] });
    Check(salida!.Dias == Web_App.Models.Catalogo.DiasOperacion.Sabados && catTransport.LastPath == "/api/administracion/catalogo/salidas/s1"
        && catTransport.LastBody!.Contains("\"dias\":\"domingosYFeriados\"") && catTransport.LastBody.Contains("\"hora\":\"05:20:00\"") && catTransport.LastBody.Contains("\"orden\":3"),
        "update salida sends enum as camelCase text and horas by orden");
    catTransport.Reply = _ => Task.FromResult(Response(201, "{\"fecha\":\"2026-12-25\",\"nombre\":\"Navidad\"}"));
    await cat.CrearFeriadoAsync(new() { Fecha = new DateOnly(2026, 12, 25), Nombre = "Navidad" });
    Check(catTransport.LastMethod == "POST" && catTransport.LastPath == "/api/administracion/catalogo/feriados" && catTransport.LastBody!.Contains("\"fecha\":\"2026-12-25\""), "create feriado posts an ISO date");
    catTransport.Reply = _ => Task.FromResult(Response(200, "{\"fecha\":\"2026-12-25\",\"nombre\":\"Navidad 2\"}"));
    await cat.ActualizarFeriadoAsync(new DateOnly(2026, 12, 25), new() { Nombre = "Navidad 2" });
    Check(catTransport.LastMethod == "PUT" && catTransport.LastPath == "/api/administracion/catalogo/feriados/2026-12-25", "update feriado puts to the yyyy-MM-dd route");
    catTransport.Reply = _ => Task.FromResult(Response(201, "{\"id\":\"e2\",\"bloqueId\":null,\"desde\":\"2026-12-24\",\"hasta\":\"2026-12-26\",\"tipo\":\"sinServicio\",\"motivo\":\"M\"}"));
    await cat.CrearExcepcionAsync(new() { Desde = new DateOnly(2026, 12, 24), Hasta = new DateOnly(2026, 12, 26), Tipo = Web_App.Models.Catalogo.TipoExcepcion.SinServicio, Motivo = "M" });
    Check(catTransport.LastMethod == "POST" && catTransport.LastPath == "/api/administracion/catalogo/excepciones" && catTransport.LastBody!.Contains("\"tipo\":\"sinServicio\"")
        && catTransport.LastBody.Contains("\"bloqueId\":null"), "create excepcion posts tipo as camelCase text and a null bloqueId for all blocks");
    await cat.ActualizarExcepcionAsync("e2", new() { Desde = new DateOnly(2026, 12, 24), Hasta = new DateOnly(2026, 12, 26), Tipo = Web_App.Models.Catalogo.TipoExcepcion.SinServicio, Motivo = "M" });
    Check(catTransport.LastMethod == "PUT" && catTransport.LastPath == "/api/administracion/catalogo/excepciones/e2", "update excepcion puts to /excepciones/{id}");

    catTransport.Reply = _ => Task.FromResult(Response(204));
    var deletes = new (Func<Task<string?>> Call, string Path)[] {
        (() => cat.EliminarBloqueAsync("b1"), "/api/administracion/catalogo/bloques/b1"),
        (() => cat.EliminarRutaAsync("r1"), "/api/administracion/catalogo/rutas/r1"),
        (() => cat.EliminarSalidaAsync("s1"), "/api/administracion/catalogo/salidas/s1"),
        (() => cat.EliminarFeriadoAsync(new DateOnly(2026, 12, 25)), "/api/administracion/catalogo/feriados/2026-12-25"),
        (() => cat.EliminarExcepcionAsync("e1"), "/api/administracion/catalogo/excepciones/e1") };
    foreach (var (call, path) in deletes)
    {
        var err = await call();
        Check(err == null && catTransport.LastMethod == "DELETE" && catTransport.LastPath == path && catTransport.LastBody == null && catTransport.LastBearer == bearer, $"DELETE {path} with 204 succeeds");
    }

    catTransport.Reply = _ => Task.FromResult(Plain(400, "Una ruta necesita al menos dos paradas."));
    var (_, bad) = await cat.CrearRutaAsync(new());
    Check(bad == "Una ruta necesita al menos dos paradas.", "catalog client shows the API reason for 400");
    catTransport.Reply = _ => Task.FromResult(Plain(409, "Ya existe una ruta con la clave R1."));
    var (_, conflict) = await cat.CrearRutaAsync(new());
    Check(conflict == "Ya existe una ruta con la clave R1.", "catalog client shows the API reason for 409");
    catTransport.Reply = _ => Task.FromResult(Plain(409, ""));
    Check((await cat.EliminarSalidaAsync("s1")) == "La operación entra en conflicto con el estado actual del catálogo.", "409 without a body falls back to a Spanish text");
    catTransport.Reply = _ => Task.FromResult(Plain(400, ""));
    Check((await cat.EliminarSalidaAsync("s1")) == "Los datos enviados no son válidos. Revisalos y reintentá.", "400 without a body falls back to a Spanish text");
    catTransport.Reply = _ => Task.FromResult(Response(404));
    Check((await cat.EliminarSalidaAsync("s1")) == "El elemento no existe o ya fue dado de baja.", "404 maps to the not-found text");
    catTransport.Reply = _ => Task.FromResult(Response(403));
    var (_, forbidden) = await cat.ObtenerAsync();
    Check(forbidden == "La API denegó el acceso de administrador.", "403 keeps the administrator denial text");
    catTransport.Reply = _ => throw new HttpRequestException("private detail");
    var (_, offline) = await cat.ObtenerAsync();
    Check(offline == "No se pudo contactar con la API. Revisá la conexión y reintentá." && !offline.Contains("private"), "network failure shows the retry text");
    catTransport.Reply = _ => Task.FromResult(Response(200, "no es json"));
    var (_, malformed) = await cat.ObtenerAsync();
    Check(malformed == "La respuesta de la API no tiene el formato esperado.", "malformed success body is reported, not thrown");
    using var anonScope = catProvider.CreateScope();
    var (_, anon) = await anonScope.ServiceProvider.GetRequiredService<Web_App.Services.Catalogo.AdministracionCatalogoCliente>().ObtenerAsync();
    Check(anon == "Ingresá con una sesión activa.", "catalog client sends nothing without a session");
}
// Página y componentes del catálogo (comprobaciones estructurales, no de renderizado).
string catalogPage = WebSource("Components/Pages/Admin/AdministracionCatalogo.razor");
Check(catalogPage.Contains("@page \"/admin/catalogo\"") && catalogPage.Contains("Sesion.ProbarAdministradorAsync()") && catalogPage.Contains("!Sesion.Estado.Autenticada")
    && catalogPage.Contains("ConfirmarBajaAsync") && catalogPage.Contains("Es una baja lógica") && catalogPage.Contains("Reintentar") && catalogPage.Contains("Cargando el catálogo"),
    "catalog page: route, administrator probe, login prompt, confirmation with baja lógica text, loading and retry (source check)");
string rutasSource = WebSource("Components/Admin/Catalogo/SeccionRutas.razor"), salidasSource = WebSource("Components/Admin/Catalogo/SeccionSalidas.razor");
Check(rutasSource.Contains("solo a las próximas generaciones") && salidasSource.Contains("solo a las próximas generaciones")
    && rutasSource.Contains("ParadasBloqueadas") && salidasSource.Contains("Una salida no cambia de ruta"),
    "ruta/salida editors warn that changes apply only to future generations and lock stops with active salidas (source check)");
Check(WebSource("Components/Layout/NavMenu.razor").Contains("href=\"admin/catalogo\""), "navigation links the catalog page next to the operational admin link (source check)");
// FIN-023: public passenger sign-up client (anonymous, typed contract, never opens a session).
SolicitudRegistroDto Registration() => new() { Nombre = "Ana Prueba", Correo = "nueva@example.invalid", Contrasena = "ficticia-1" };
const string registrationOk = "{\"correo\":\"nueva@example.invalid\",\"rol\":\"pasajero\"}";
ServiceProvider RegistrationProvider(FakeHandler handler, string? url = "https://api.example.invalid/")
{
    var services = new ServiceCollection();
    services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Api:BaseUrl"] = url }).Build());
    services.AddSingleton<TimeProvider>(new TestClock());
    services.AddHttpClient("Autenticacion").ConfigurePrimaryHttpMessageHandler(() => handler);
    services.AddScoped<ISesionCliente, SesionCliente>();
    services.AddScoped<RegistroCliente>();
    services.AddScoped<RegistroPendiente>();
    return services.BuildServiceProvider();
}
var regFake = new FakeHandler();
using (var regProvider = RegistrationProvider(regFake))
using (var regScope = regProvider.CreateScope())
{
    var reg = regScope.ServiceProvider.GetRequiredService<RegistroCliente>();
    var regSession = regScope.ServiceProvider.GetRequiredService<ISesionCliente>();
    regFake.Reply = _ => Task.FromResult(Response(201, registrationOk));
    var created = await reg.RegistrarAsync(Registration());
    Check(created == new ResultadoAutenticacion(true, 201, "registroConfirmado", "Cuenta creada. Ya podés ingresar.") && regFake.Calls == 1,
        "registration 201 maps to success");
    Check(regFake.LastMethod == "POST" && regFake.LastPath == "/api/autenticacion/registro" && regFake.LastQuery == "" && regFake.LastBearer == null,
        "registration exact request: POST, path, no query, no Authorization");
    Check(regFake.LastBody == "{\"nombre\":\"Ana Prueba\",\"correo\":\"nueva@example.invalid\",\"contrasena\":\"ficticia-1\"}",
        "registration exact JSON body (nombre, correo, contrasena only)");
    Check(!regSession.Estado.Autenticada && regSession.Estado.Rol == null, "registration success never opens a session");

    regFake.Reply = _ => Task.FromResult(Response(409, "{\"codigo\":\"correoRegistrado\",\"mensaje\":\"Ya existe una cuenta con ese correo.\"}"));
    var dup = await reg.RegistrarAsync(Registration());
    Check(dup == new ResultadoAutenticacion(false, 409, "correoRegistrado", "Ya existe una cuenta con ese correo."), "registration 409 maps to correoRegistrado with server message");
    regFake.Reply = _ => Task.FromResult(Response(409, "{\"codigo\":\"otro\",\"mensaje\":\"secreto\"}"));
    var otherConflict = await reg.RegistrarAsync(Registration());
    Check(!otherConflict.Exito && otherConflict.Codigo == "respuestaInvalida" && !otherConflict.Mensaje.Contains("secreto"), "registration unknown 409 body is not echoed");

    regFake.Reply = _ => Task.FromResult(Response(400, "{\"title\":\"x\",\"errors\":{\"Contrasena\":[\"La contraseña debe tener entre 8 y 255 caracteres.\"],\"Correo\":[\"El correo no es válido.\"]}}"));
    var invalid = await reg.RegistrarAsync(Registration());
    Check(!invalid.Exito && invalid.EstadoHttp == 400 && invalid.Codigo == "validacion"
        && invalid.Mensaje == "La contraseña debe tener entre 8 y 255 caracteres. El correo no es válido.", "registration 400 known messages are shown");
    regFake.Reply = _ => Task.FromResult(Response(400, "{\"errors\":{\"Nombre\":[\"mensaje desconocido\"]}}"));
    var unknown400 = await reg.RegistrarAsync(Registration());
    Check(!unknown400.Exito && unknown400.Codigo == "respuestaInvalida" && !unknown400.Mensaje.Contains("desconocido"), "registration unknown 400 message is not echoed");

    regFake.Reply = _ => Task.FromResult(Response(500, "stack trace secreto"));
    var server = await reg.RegistrarAsync(Registration());
    Check(!server.Exito && server.EstadoHttp == 500 && server.Codigo == "servidor" && !server.Mensaje.Contains("secreto"), "registration 500 maps to retryable server error");
    regFake.Reply = _ => throw new HttpRequestException("private detail");
    var offlineReg = await reg.RegistrarAsync(Registration());
    Check(!offlineReg.Exito && offlineReg.EstadoHttp == null && offlineReg.Codigo == "red" && !offlineReg.Mensaje.Contains("private"), "registration network failure is sanitized and retryable");
    regFake.Reply = _ => throw new TaskCanceledException();
    var timeoutReg = await reg.RegistrarAsync(Registration());
    Check(!timeoutReg.Exito && timeoutReg.Codigo == "tiempoAgotado", "registration timeout maps to retryable error");
    regFake.Reply = _ => Task.FromResult(Response(201, "{\"correo\":\"nueva@example.invalid\",\"rol\":\"administrador\"}"));
    var wrongRole = await reg.RegistrarAsync(Registration());
    Check(!wrongRole.Exito && wrongRole.Codigo == "respuestaInvalida", "registration 201 with a non-passenger role is rejected");
    regFake.Reply = _ => Task.FromResult(Response(201, "no es json"));
    Check(!(await reg.RegistrarAsync(Registration())).Exito, "registration 201 with malformed body is rejected");
    regFake.Reply = _ => Task.FromResult(Response(302));
    Check(!(await reg.RegistrarAsync(Registration())).Exito, "registration unexpected status is rejected");

    int before = regFake.Calls;
    var localInvalid = await reg.RegistrarAsync(new SolicitudRegistroDto { Nombre = "", Correo = "x", Contrasena = "corta" });
    Check(!localInvalid.Exito && localInvalid.Codigo == "validacion" && regFake.Calls == before
        && localInvalid.Mensaje.Contains("El nombre es obligatorio.") && localInvalid.Mensaje.Contains("El correo no es válido.")
        && localInvalid.Mensaje.Contains("La contraseña debe tener entre 8 y 255 caracteres."), "registration validates locally before sending");

    var gate = new TaskCompletionSource<HttpResponseMessage>();
    regFake.Reply = _ => gate.Task;
    var regFirst = reg.RegistrarAsync(Registration());
    var second = await reg.RegistrarAsync(Registration());
    Check(!second.Exito && second.Codigo == "ocupado" && regFake.Calls == before + 1, "registration blocks duplicate concurrent submissions");
    gate.SetResult(Response(201, registrationOk));
    Check((await regFirst).Exito, "registration completes after the blocked duplicate");
}
foreach (var url in new string?[] { null, "http://api.example.invalid", "https://api.example.invalid/?q=1" })
{
    var transport = new FakeHandler();
    using var p = RegistrationProvider(transport, url);
    using var s = p.CreateScope();
    var r = await s.ServiceProvider.GetRequiredService<RegistroCliente>().RegistrarAsync(Registration());
    Check(!r.Exito && r.Codigo == "configuracion" && r.Mensaje.Contains("Api:BaseUrl") && transport.Calls == 0, "registration unsafe/missing URL fails before transport");
}
using (var pendingProvider = RegistrationProvider(new FakeHandler()))
{
    using var s1 = pendingProvider.CreateScope();
    var holder = s1.ServiceProvider.GetRequiredService<RegistroPendiente>();
    Check(holder.Consumir() == null, "no pending registration notice by default");
    holder.Publicar("nueva@example.invalid");
    Check(holder.Consumir() == "nueva@example.invalid" && holder.Consumir() == null, "pending registration email is consumed exactly once");
    holder.Publicar("nueva@example.invalid");
    using var s2 = pendingProvider.CreateScope();
    Check(s2.ServiceProvider.GetRequiredService<RegistroPendiente>().Consumir() == null, "pending registration email is isolated per circuit");
}
string registroPage = WebSource("Components/Pages/Registro.razor");
Check(registroPage.Contains("@page \"/registro\"") && registroPage.Contains("<DataAnnotationsValidator />") && registroPage.Contains("<ResumenValidacion />")
    && registroPage.Contains("<fieldset disabled=\"@Ocupada\">") && registroPage.Contains("aria-busy=") && registroPage.Contains("ClienteRegistro.RegistrarAsync")
    && registroPage.Contains("Pendiente.Publicar") && registroPage.Contains("NavigateTo(\"ingreso\")")
    && !registroPage.Contains("NavigateTo($") && !registroPage.Contains("?correo") && registroPage.Contains("ValidationMessage For=\"() => _solicitud.Nombre\""),
    "registration page wiring: validation, busy fieldset, publish then navigate without email in the URL (source check)");
string loginForRegistration = WebSource("Components/Pages/Login.razor");
Check(loginForRegistration.Contains("Pendiente.Consumir()") && loginForRegistration.Contains("href=\"registro\"") && loginForRegistration.Contains("¿No tenés cuenta?"),
    "login consumes the pending email and links to registration (source check)");
var navAnon = System.Text.RegularExpressions.Regex.Match(WebSource("Components/Layout/NavMenu.razor"), @"else\s*\{(?<anon>[^}]*)\}");
Check(navAnon.Success && navAnon.Groups["anon"].Value.Contains("href=\"ingreso\"") && navAnon.Groups["anon"].Value.Contains("href=\"registro\"")
    && System.Text.RegularExpressions.Regex.Matches(WebSource("Components/Layout/NavMenu.razor"), "href=\"registro\"").Count == 1,
    "menu shows 'Crear cuenta' only in the unauthenticated branch (source check)");
Check(source.Contains("AddScoped<RegistroCliente>()") && source.Contains("AddScoped<RegistroPendiente>()"), "registration services are scoped per circuit (source check)");
// FIN-027: proxy/health composition like the API (Production trusts Railway's edge); no listener, API or database.
async Task<(DefaultHttpContext Context, int Calls, string Body)> ProxyHop(string environment,
    string? peer, string? proto, string path = "/ingreso", string scheme = "http", string method = "GET")
{
    using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
    var pipeline = new ApplicationBuilder(services);
    pipeline.UsarProxyYSalud(new ProxyTestEnvironment { EnvironmentName = environment });
    pipeline.UseMiddleware<LimiteIngresoHttps>();
    pipeline.Use(next => new HttpsRedirectionMiddleware(next,
        Options.Create(new HttpsRedirectionOptions { HttpsPort = 443 }), new ConfigurationBuilder().Build(),
        NullLoggerFactory.Instance, new ServerAddressesFeature()).Invoke);
    int reached = 0;
    pipeline.Run(ctx => { reached++; ctx.Response.StatusCode = 202; return Task.CompletedTask; });
    var context = new DefaultHttpContext();
    context.Request.Scheme = scheme;
    context.Request.Method = method;
    context.Request.Path = path;
    context.Request.Host = new HostString("web.example.invalid");
    context.Connection.RemoteIpAddress = peer == null ? null : IPAddress.Parse(peer);
    if (proto != null) context.Request.Headers["X-Forwarded-Proto"] = proto;
    context.Request.Headers["X-Forwarded-Host"] = "spoof.example.invalid";
    context.Request.Headers["X-Forwarded-For"] = "198.51.100.42";
    using var body = new MemoryStream();
    context.Response.Body = body;
    await pipeline.Build()(context);
    return (context, reached, Encoding.UTF8.GetString(body.ToArray()));
}
foreach (string path in new[] { "/ingreso", "/_blazor", "/_blazor/negotiate" })
{
    foreach (var (peer, proto, accepted) in new (string, string?, bool)[]
    {
        ("10.0.0.7", "https", true), ("192.0.2.11", "https", true), ("::1", "https", true),
        ("10.0.0.7", "http", false), ("10.0.0.7", null, false),
        ("10.0.0.7", "https, http", false), ("10.0.0.7", "http, https", true)
    })
    {
        var observed = await ProxyHop("Production", peer, proto, path);
        Check(observed.Context.Response.StatusCode == (accepted ? 202 : 400)
            && observed.Calls == (accepted ? 1 : 0), $"production proxy {path} peer={peer} proto={proto}");
        Check(observed.Context.Request.Host.Host == "web.example.invalid", "forwarded host ignored");
    }
}
var forwardedClient = await ProxyHop("Production", "10.0.0.7", "https");
Check(forwardedClient.Context.Connection.RemoteIpAddress?.ToString() == "198.51.100.42", "production takes the client IP from X-Forwarded-For like the API");
foreach (string environment in new[] { "Development", "Staging" })
{
    foreach (string path in new[] { "/ingreso", "/_blazor", "/_blazor/negotiate" })
        foreach (string peer in new[] { "10.0.0.7", "127.0.0.1", "::1" })
        {
            var ignored = await ProxyHop(environment, peer, "https", path);
            Check(ignored.Calls == 0 && ignored.Context.Response.StatusCode == 400
                && ignored.Context.Connection.RemoteIpAddress?.ToString() == peer, $"{environment} ignores forwarded headers on {path} from {peer}");
        }
    Check((await ProxyHop(environment, "10.0.0.7", null, scheme: "https")).Calls == 1, $"{environment} direct HTTPS unchanged");
}
foreach (string environment in new[] { "Production", "Development" })
    foreach (string method in new[] { "GET", "HEAD" })
    {
        var health = await ProxyHop(environment, "10.0.0.7", null, "/health", method: method);
        Check(health.Context.Response.StatusCode == 200 && health.Calls == 0
            && !health.Context.Response.Headers.ContainsKey("Location")
            && health.Body == (method == "HEAD" ? "" : "Healthy"), $"public HTTP health in {environment} terminates without external dependencies");
    }
int proxyIndex = source.IndexOf("app.UsarProxyYSalud(app.Environment);", StringComparison.Ordinal);
Check(proxyIndex >= 0 && proxyIndex < source.IndexOf("app.UseHsts();", StringComparison.Ordinal)
    && proxyIndex < guardIndex && redirectIndex < source.IndexOf("app.UseAntiforgery();", StringComparison.Ordinal),
    "production proxy and health before HSTS, guard, redirect and antiforgery (source check)");
// FIN-027: the SDK restores blazor.web.js (Microsoft.AspNetCore.App.Internal.Assets) only when it sees .razor files,
// so the image must restore with the sources copied; a csproj-only restore plus --no-restore publishes without it.
string dockerfile = ancestor == null ? "" : File.ReadAllText(Path.Combine(ancestor.FullName, "src/Web/Web-App/Dockerfile"));
int copySources = dockerfile.IndexOf("COPY Web-App/ Web-App/", StringComparison.Ordinal);
int firstRestore = dockerfile.IndexOf("dotnet restore", StringComparison.Ordinal);
int publish = dockerfile.IndexOf("dotnet publish", StringComparison.Ordinal);
Check(copySources >= 0 && publish > copySources && (firstRestore < 0 || firstRestore > copySources),
    "Dockerfile restores after copying the .razor sources so blazor.web.js is published (source check)");
// FIN-044: password recovery pages (guard, typed client, rendering without the secret token).
foreach (var page in new[] { "/recuperar-contrasena", "/restablecer-contrasena", "/ReStAbLeCeR-Contrasena/", "/recuperar-contrasena/continuacion" })
{
    var insecure = await FirstHop("http", "GET", page);
    Check(insecure.Context.Response.StatusCode == 400 && insecure.NextCalls == 0 && insecure.Body == httpGuardBody
        && insecure.Context.Response.Headers.CacheControl == "no-store" && !insecure.Context.Response.Headers.ContainsKey("Location"),
        $"FIN-044 HTTP {page} rejects like /ingreso");
    var secure = await FirstHop("https", "GET", page);
    Check(secure.NextCalls == 1 && secure.Context.Response.StatusCode == 200 && secure.Context.Response.Headers.CacheControl == "no-store"
        && secure.Context.Response.Headers["Referrer-Policy"] == "no-referrer", $"FIN-044 HTTPS {page} continues with no-store and no-referrer");
}
foreach (var page in new[] { "/recuperar-contrasenas", "/restablecer-contrasenax" })
    Check((await FirstHop("http", "GET", page)).NextCalls == 1, $"FIN-044 sibling HTTP {page} is not guarded");
Check(!secureIngreso.Context.Response.Headers.ContainsKey("Referrer-Policy") && !secureIngreso.Context.Response.Headers.ContainsKey("Cache-Control"),
    "FIN-044 preserves HTTPS ingreso headers");

const string secreto = "tokenSecretoDePrueba_abc-123";
const string constante = "Si el correo corresponde a una cuenta, vas a recibir un enlace para restablecer la contraseña.";
const string enlaceMalo = "El enlace no es válido o ya venció. Pedí uno nuevo.";
ServiceProvider RecoveryProvider(FakeHandler handler, string? url = "https://api.example.invalid/")
{
    var services = new ServiceCollection();
    services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Api:BaseUrl"] = url }).Build());
    services.AddSingleton<TimeProvider>(new TestClock());
    services.AddHttpClient("Autenticacion").ConfigurePrimaryHttpMessageHandler(() => handler);
    services.AddScoped<RecuperacionCliente>();
    return services.BuildServiceProvider();
}
SolicitudRecuperacionDto Pedido() => new() { Correo = "prueba@example.invalid" };
SolicitudRestablecimientoDto Cambio() => new() { Token = secreto, ContrasenaNueva = "ficticia-nueva" };
var recFake = new FakeHandler();
using (var recProvider = RecoveryProvider(recFake))
using (var recScope = recProvider.CreateScope())
{
    var rec = recScope.ServiceProvider.GetRequiredService<RecuperacionCliente>();
    recFake.Reply = _ => Task.FromResult(Response(202, $"{{\"mensaje\":\"{constante}\"}}"));
    var asked = await rec.SolicitarAsync(Pedido());
    Check(asked == new ResultadoAutenticacion(true, 202, "pedidoRecibido", constante), "recovery request 202 shows the API constant message");
    Check(recFake.LastMethod == "POST" && recFake.LastPath == "/api/autenticacion/recuperacion" && recFake.LastQuery == "" && recFake.LastBearer == null
        && recFake.LastBody == "{\"correo\":\"prueba@example.invalid\"}", "recovery request exact anonymous POST");

    recFake.Reply = _ => Task.FromResult(Response(204));
    var changed = await rec.RestablecerAsync(Cambio());
    Check(changed.Exito && changed.EstadoHttp == 204 && changed.Codigo == "contrasenaCambiada", "reset 204 maps to success");
    Check(recFake.LastMethod == "POST" && recFake.LastPath == "/api/autenticacion/restablecimiento" && recFake.LastQuery == "" && recFake.LastBearer == null
        && recFake.LastBody == $"{{\"token\":\"{secreto}\",\"contrasenaNueva\":\"ficticia-nueva\"}}", "reset sends the token only in the body to the API");

    recFake.Reply = _ => Task.FromResult(Response(400, $"{{\"codigo\":\"enlaceInvalido\",\"mensaje\":\"{enlaceMalo}\"}}"));
    var badLink = await rec.RestablecerAsync(Cambio());
    Check(badLink == new ResultadoAutenticacion(false, 400, "enlaceInvalido", enlaceMalo), "reset 400 enlaceInvalido is recognised");
    recFake.Reply = _ => Task.FromResult(Response(400, "{\"errors\":{\"ContrasenaNueva\":[\"La contraseña debe tener entre 8 y 255 caracteres.\"]}}"));
    var weak = await rec.RestablecerAsync(Cambio());
    Check(weak.Codigo == "validacion" && weak.Mensaje == "La contraseña debe tener entre 8 y 255 caracteres.", "reset validation message is shown");
    recFake.Reply = _ => Task.FromResult(Response(400, $"{{\"errors\":{{\"Token\":[\"{secreto}\"]}}}}"));
    var echo = await rec.RestablecerAsync(Cambio());
    Check(echo.Codigo == "respuestaInvalida" && !echo.Mensaje.Contains(secreto), "reset unknown 400 body is never echoed");

    const string unavailable = "La recuperación de contraseña no está disponible en este entorno.";
    foreach (var send in new (string Name, Func<Task<ResultadoAutenticacion>> Call)[] {
        ("request", () => rec.SolicitarAsync(Pedido())), ("reset", () => rec.RestablecerAsync(Cambio())) })
    {
        recFake.Reply = _ => Task.FromResult(Response(503, $"{{\"codigo\":\"recuperacionNoDisponible\",\"mensaje\":\"{unavailable}\"}}"));
        var off = await send.Call();
        Check(off == new ResultadoAutenticacion(false, 503, "recuperacionNoDisponible", unavailable), $"{send.Name} 503 recuperacionNoDisponible is explained");
        recFake.Reply = _ => Task.FromResult(Response(500, "stack secreto"));
        var server = await send.Call();
        Check(!server.Exito && server.Codigo == "servidor" && !server.Mensaje.Contains("secreto"), $"{send.Name} 500 is sanitized");
        recFake.Reply = _ => throw new HttpRequestException("private " + secreto);
        var offline = await send.Call();
        Check(offline.Codigo == "red" && !offline.Mensaje.Contains(secreto), $"{send.Name} connection failure is sanitized");
        recFake.Reply = _ => Task.FromResult(Response(200, "no es json"));
        Check((await send.Call()).Codigo == "respuestaInvalida", $"{send.Name} unexpected status is rejected");
    }
    recFake.Reply = _ => throw new TaskCanceledException();
    var askTimeout = await rec.SolicitarAsync(Pedido());
    Check(askTimeout.Codigo == "tiempoAgotado" && askTimeout.Mensaje.Contains("No sabemos si el pedido llegó"), "request timeout is reported as ambiguous");
    var resetTimeout = await rec.RestablecerAsync(Cambio());
    Check(resetTimeout.Codigo == "tiempoAgotado" && resetTimeout.Mensaje.Contains("No sabemos si la contraseña se cambió"), "reset timeout is reported as ambiguous");

    int before = recFake.Calls;
    Check((await rec.SolicitarAsync(new() { Correo = "x" })).Codigo == "validacion"
        && (await rec.RestablecerAsync(new() { Token = secreto, ContrasenaNueva = new string('a', 7) })).Codigo == "validacion"
        && (await rec.RestablecerAsync(new() { Token = secreto, ContrasenaNueva = new string('a', 256) })).Codigo == "validacion"
        && recFake.Calls == before, "recovery inputs are validated before sending");
    recFake.Reply = _ => Task.FromResult(Response(204));
    Check((await rec.RestablecerAsync(new() { Token = secreto, ContrasenaNueva = new string('a', 8) })).Exito
        && (await rec.RestablecerAsync(new() { Token = secreto, ContrasenaNueva = new string('a', 255) })).Exito, "8 and 255 characters are accepted");

    var gate = new TaskCompletionSource<HttpResponseMessage>();
    recFake.Reply = _ => gate.Task;
    before = recFake.Calls;
    var enCurso = rec.RestablecerAsync(Cambio());
    var repetido = await rec.RestablecerAsync(Cambio());
    Check(repetido.Codigo == "ocupado" && recFake.Calls == before + 1, "recovery blocks duplicate concurrent submissions");
    gate.SetResult(Response(204));
    await enCurso;
}
{
    var transport = new FakeHandler();
    using var p = RecoveryProvider(transport, "http://api.example.invalid");
    using var s = p.CreateScope();
    var r = await s.ServiceProvider.GetRequiredService<RecuperacionCliente>().RestablecerAsync(Cambio());
    Check(r.Codigo == "configuracion" && transport.Calls == 0, "recovery unsafe URL fails before transport");
}
var mismatch = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
var formulario = new FormularioRestablecimiento { Contrasena = "ficticia-nueva", Confirmacion = "otra-distinta" };
Check(!System.ComponentModel.DataAnnotations.Validator.TryValidateObject(formulario, new(formulario), mismatch, true)
    && mismatch.Single().ErrorMessage == "Las contraseñas no coinciden.", "reset form requires matching confirmation");

// Static rendering through the real components: the token never reaches the markup.
async Task<(string Html, int Calls)> Render<TPage>(string uri) where TPage : Microsoft.AspNetCore.Components.IComponent
{
    var transport = new FakeHandler();
    var builder = WebApplication.CreateBuilder();
    builder.Logging.ClearProviders();
    var services = builder.Services;
    services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
    services.AddSingleton<TimeProvider>(new TestClock());
    services.AddHttpClient("Autenticacion").ConfigurePrimaryHttpMessageHandler(() => transport);
    services.AddScoped<ISesionCliente, SesionCliente>();
    services.AddScoped<RecuperacionCliente>();
    services.AddScoped<Microsoft.AspNetCore.Components.NavigationManager>(_ => new TestNavigation(uri));
    services.AddScoped<Microsoft.AspNetCore.Components.Forms.AntiforgeryStateProvider, TestAntiforgery>();
    services.AddRazorComponents();
    await using var app = builder.Build();
    await using var s = app.Services.CreateAsyncScope();
    await using var renderer = new Microsoft.AspNetCore.Components.Web.HtmlRenderer(s.ServiceProvider, NullLoggerFactory.Instance);
    var html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<TPage>()).ToHtmlString());
    return (WebUtility.HtmlDecode(html), transport.Calls);
}
var conToken = await Render<Web_App.Components.Pages.RestablecerContrasena>("https://web.example.invalid/restablecer-contrasena?token=" + secreto);
Check(conToken.Html.Contains("id=\"contrasena-nueva\"") && conToken.Html.Contains("id=\"confirmacion\"") && conToken.Html.Contains("autocomplete=\"new-password\"")
    && !conToken.Html.Contains(secreto) && conToken.Calls == 0, "reset page with a token renders the form and never the token");
var sinToken = await Render<Web_App.Components.Pages.RestablecerContrasena>("https://web.example.invalid/restablecer-contrasena");
Check(sinToken.Html.Contains(enlaceMalo) && sinToken.Html.Contains("href=\"recuperar-contrasena\"") && !sinToken.Html.Contains("type=\"password\"")
    && sinToken.Calls == 0, "reset page without a token shows the invalid-link state without calling the API");
var pedidoPagina = await Render<Web_App.Components.Pages.RecuperarContrasena>("https://web.example.invalid/recuperar-contrasena");
Check(pedidoPagina.Html.Contains("<label for=\"correo\">") && pedidoPagina.Html.Contains("href=\"ingreso\""), "request page renders a labelled email form");

var enlaceReset = Web_App.Components.Layout.MainLayout.EnlaceContenidoPara("https://web.example.invalid/restablecer-contrasena?token=" + secreto);
Check(enlaceReset == "https://web.example.invalid/restablecer-contrasena#contenido", "skip link drops the token on the reset page");
Check(Web_App.Components.Layout.MainLayout.EnlaceContenidoPara("https://web.example.invalid/ReStablecer-Contrasena/?token=" + secreto) is var variante && !variante.Contains(secreto),
    "skip link drops the token regardless of casing");
Check(Web_App.Components.Layout.MainLayout.EnlaceContenidoPara("https://web.example.invalid/itinerarios?origen=a#x") == "https://web.example.invalid/itinerarios?origen=a#contenido",
    "skip link keeps the query on other pages");

string resetPage = WebSource("Components/Pages/RestablecerContrasena.razor"), askPage = WebSource("Components/Pages/RecuperarContrasena.razor");
Check(resetPage.Contains("NavigateTo(\"restablecer-contrasena\", replace: true)") && resetPage.Contains("Sesion.Descartar()") && resetPage.Contains("Layout?.Actualizar()")
    && resetPage.Contains("Se cerraron todas las sesiones") && resetPage.Contains("name=\"referrer\" content=\"no-referrer\"")
    && resetPage.Contains("if (Ocupada") && !resetPage.Contains("localStorage") && !resetPage.Contains("ILogger"),
    "reset page removes the token from the URL, discards the local session and guards resubmits (source check)");
Check(askPage.Contains("@page \"/recuperar-contrasena\"") && askPage.Contains("<ResumenValidacion />") && askPage.Contains("<fieldset disabled=")
    && askPage.Contains("aria-busy=") && askPage.Contains("if (Ocupada) return;"), "request page follows the form pattern (source check)");
Check(WebSource("Components/Pages/Login.razor").Contains("<a href=\"recuperar-contrasena\">Olvidé mi contraseña</a>"), "login links to password recovery (source check)");
Check(source.Contains("AddScoped<RecuperacionCliente>()"), "recovery client is scoped per circuit (source check)");
foreach (var settings in new[] { "appsettings.json", "appsettings.Development.json" })
    Check(WebSource(settings).Contains("\"Microsoft.AspNetCore\": \"Warning\""), $"{settings} keeps request query logging off (source check)");
await VendedorChecks.RunAsync(Check);
Console.WriteLine($"{checks - failures}/{checks} PASS");
return failures == 0 ? 0 : 1;

class TestClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
}

class FakeHandler : HttpMessageHandler
{
    public Func<HttpRequestMessage, Task<HttpResponseMessage>> Reply { get; set; } = _ => throw new InvalidOperationException("Unexpected transport call");
    public int Calls { get; private set; }
    public string? LastMethod, LastPath, LastQuery, LastBody, LastBearer;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        LastMethod = request.Method.Method;
        LastPath = request.RequestUri?.AbsolutePath;
        LastQuery = request.RequestUri?.Query;
        LastBearer = request.Headers.Authorization?.ToString();
        LastBody = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        return await Reply(request);
    }
}

class TestNavigation : Microsoft.AspNetCore.Components.NavigationManager
{
    public TestNavigation(string uri) => Initialize(new Uri(uri).GetLeftPart(UriPartial.Authority) + "/", uri);
    public string? Destino { get; private set; }
    protected override void NavigateToCore(string uri, bool forceLoad) => Destino = uri;
    protected override void NavigateToCore(string uri, Microsoft.AspNetCore.Components.NavigationOptions options) => Destino = uri;
}

class TestAntiforgery : Microsoft.AspNetCore.Components.Forms.AntiforgeryStateProvider
{
    public override Microsoft.AspNetCore.Components.Forms.AntiforgeryRequestToken? GetAntiforgeryToken() => null;
}

class ProxyTestEnvironment : Microsoft.Extensions.Hosting.IHostEnvironment
{
    public string EnvironmentName { get; set; } = "Production";
    public string ApplicationName { get; set; } = "Web-App";
    public string ContentRootPath { get; set; } = "";
    public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
}
