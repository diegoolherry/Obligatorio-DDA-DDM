using System.Net;
using System.Net.Http.Headers;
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
using Microsoft.Extensions.Logging;
using MySql.EntityFrameworkCore.Extensions;

// FIN-019: compras del pasajero (GET /api/compras). Pruebas deterministas, sin MySQL: el servicio y el controller
// reales corren contra un repositorio en memoria que, como la consulta real, filtra por el dueño del token.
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

// Reloj: 2026-11-24 15:00 UTC = 12:00 en Montevideo (UTC-3).
var ahora = new DateTime(2026, 11, 24, 15, 0, 0, DateTimeKind.Utc);
var parametros = new ParametrosUbicacion { ZonaHoraria = TimeZoneInfo.FindSystemTimeZoneById("America/Montevideo") };

const string Pasajero1 = "pasajero-publico-1";
const string Pasajero2 = "pasajero-publico-2";
const string PasajeroInactivo = "pasajero-inactivo";
var hoy = new DateTime(2026, 11, 24);

TicketRegistro Ticket(string id, int orden, string origen, string destino, DateTime salida, DateTime? usado = null, int? asiento = null, bool pagoDevuelto = false) =>
    new(id, $"QR{id.Replace("-", "")}".PadRight(64, '0'), usado, orden, $"SV-{id}", $"TR-{orden}", origen, destino, salida,
        salida.AddHours(1), asiento is null ? PoliticaAsiento.SinAsiento : PoliticaAsiento.AsignacionAutomatica, asiento, pagoDevuelto);

FakeComprasRepository NuevoRepo()
{
    var repo = new FakeComprasRepository();
    // Pasajero1, compra antigua de ayer: un tramo, vencido.
    repo.Agregar(Pasajero1, new CompraPasajeroRegistro("CO-1", "IC-1", 120m, new DateTime(2026, 11, 20, 13, 0, 0, DateTimeKind.Utc), "UYU", EstadoPago.Aprobado),
        Ticket("TI-1", 1, "Ombúes", "Colonia", hoy.AddDays(-1).AddHours(9)));
    // Pasajero1, compra reciente: dos tramos (orden invertido a propósito), uno utilizado.
    repo.Agregar(Pasajero1, new CompraPasajeroRegistro("CO-2", "IC-2", 300m, new DateTime(2026, 11, 23, 18, 0, 0, DateTimeKind.Utc), "UYU", EstadoPago.Aprobado),
        Ticket("TI-3", 2, "Radial", "Colonia", hoy.AddHours(16), asiento: 7),
        Ticket("TI-2", 1, "Ombúes", "Radial", hoy.AddHours(14), usado: ahora.AddHours(-1)));
    // Pasajero2: una compra con devolución pendiente.
    repo.Agregar(Pasajero2, new CompraPasajeroRegistro("CO-9", "IC-9", 80m, new DateTime(2026, 11, 22, 12, 0, 0, DateTimeKind.Utc), "UYU", EstadoPago.DevolucionPendiente),
        Ticket("TI-9", 1, "Conchillas", "Colonia", hoy.AddDays(1).AddHours(8)));
    // FIN-013: compra con el pago Devuelto; sus tickets se conservan pero se informan anulados (aunque uno ya tenga marca de uso).
    repo.Agregar("pasajero-devuelto", new CompraPasajeroRegistro("CO-7", "IC-7", 200m, new DateTime(2026, 11, 22, 12, 0, 0, DateTimeKind.Utc), "UYU", EstadoPago.Devuelto),
        Ticket("TI-7", 1, "Ombúes", "Radial", hoy.AddHours(14), pagoDevuelto: true),
        Ticket("TI-8", 2, "Radial", "Colonia", hoy.AddHours(16), usado: ahora.AddHours(-2), pagoDevuelto: true));
    repo.Inactivos.Add(PasajeroInactivo);
    return repo;
}

// ---------- Servicio ----------
await Caso("servicio", async () =>
{
    var repo = NuevoRepo();
    var servicio = new ComprasService(repo, new RelojPrueba(ahora), parametros);
    var compras = await servicio.ListarDelPasajeroAsync(Pasajero1);
    Verificar(compras.Select(c => c.CompraId).SequenceEqual(["CO-2", "CO-1"]),
        "S1: el pasajero ve solo sus compras, la más reciente primero");
    var reciente = compras[0];
    Verificar(reciente.ImporteTotal == 300m && reciente.Moneda == "UYU" && reciente.EstadoPago == EstadoPago.Aprobado
        && reciente.ConfirmadoUtc == new DateTime(2026, 11, 23, 18, 0, 0, DateTimeKind.Utc),
        "S1: cada compra trae fecha, importe, moneda y estado del pago");
    Verificar(reciente.OrigenNombre == "Ombúes" && reciente.DestinoNombre == "Colonia" && reciente.Salida == hoy.AddHours(14),
        "S1: el itinerario va del origen del primer tramo al destino del último");
    Verificar(reciente.Tickets.Select(t => t.TicketId).SequenceEqual(["TI-2", "TI-3"]),
        "S1: los tickets de la compra van en el orden de los tramos");
    var usado = reciente.Tickets[0];
    var conAsiento = reciente.Tickets[1];
    Verificar(usado.Estado == EstadoTicket.Utilizado && usado.UsadoUtc == ahora.AddHours(-1) && usado.NumeroAsiento is null,
        "S3: un ticket validado se informa como utilizado, con su hora de uso");
    Verificar(conAsiento.Estado == EstadoTicket.SinUsar && conAsiento.NumeroAsiento == 7 && conAsiento.PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica
        && conAsiento.QrOpaco.Length == 64 && conAsiento.OrigenNombre == "Radial",
        "S1: un ticket vigente trae tramo, asiento y QR");
    Verificar(compras[1].Tickets.Single().Estado == EstadoTicket.Vencido,
        "S3: un ticket de un día anterior se informa vencido, no vigente");
    Verificar(repo.UltimoPasajeroConsultado == Pasajero1, "S2: el repositorio se consulta con la identidad del token");

    var ajenas = await servicio.ListarDelPasajeroAsync(Pasajero2);
    Verificar(ajenas.Select(c => c.CompraId).SequenceEqual(["CO-9"]) && ajenas[0].EstadoPago == EstadoPago.DevolucionPendiente,
        "S2: otro pasajero ve solo su compra y el estado de su pago");
    Verificar((await servicio.ListarDelPasajeroAsync("pasajero-sin-compras")).Count == 0,
        "S1: un pasajero sin compras recibe una lista vacía");

    var devueltas = await servicio.ListarDelPasajeroAsync("pasajero-devuelto");
    Verificar(devueltas.Count == 1 && devueltas[0].EstadoPago == EstadoPago.Devuelto && devueltas[0].Tickets.Count == 2
        && devueltas[0].Tickets.All(t => t.Estado == EstadoTicket.Anulado),
        "FIN-013: los tickets de una compra con pago devuelto se informan anulados, incluso uno ya usado");

    var rechazo = false;
    try { await servicio.ListarDelPasajeroAsync(PasajeroInactivo); }
    catch (UnauthorizedAccessException) { rechazo = true; }
    Verificar(rechazo, "S2: una cuenta que no es un pasajero activo se rechaza");
});

// ---------- HTTP real: 401/403 y contrato JSON ----------
await Caso("http", async () =>
{
    const string clave = "clave-sintetica-solo-pruebas-0123456789-abcdef";
    var configuracion = new Dictionary<string, string?>
    {
        ["Jwt:Key"] = clave, ["Jwt:Issuer"] = "berruti-api-prueba", ["Jwt:Audience"] = "berruti-clientes-prueba",
        ["ConnectionStrings:Berruti"] = "Server=localhost;Database=berrutilocal;User ID=berruti_app;Password=ficticia-no-conexion"
    };
    var repo = NuevoRepo();
    var builder = WebApplication.CreateBuilder();
    builder.WebHost.UseUrls("http://127.0.0.1:0");
    builder.Logging.ClearProviders();
    builder.Configuration.AddInMemoryCollection(configuracion);
    builder.Services.AgregarAutenticacionLocal(builder.Configuration, builder.Environment);
    builder.Services.AddSingleton<API_Berruti.Repositories.Authentication.IVersionesCredencialRepository>(new VersionesSinCambios());
    builder.Services.AddControllers().AddApplicationPart(typeof(ComprasController).Assembly)
        .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false)));
    builder.Services.AddSingleton<TimeProvider>(new RelojPrueba(ahora));
    builder.Services.AddSingleton(parametros);
    builder.Services.AddSingleton<IComprasPasajeroRepository>(repo);
    builder.Services.AddScoped<IComprasService, ComprasService>();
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
        async Task<(HttpStatusCode Estado, string Cuerpo)> Get(string ruta, string? token)
        {
            using var pedido = new HttpRequestMessage(HttpMethod.Get, ruta);
            if (token is not null) pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var respuesta = await http.SendAsync(pedido);
            return (respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync());
        }

        Verificar((await Get("/api/compras", null)).Estado == HttpStatusCode.Unauthorized, "S2: sin sesión → 401");
        Verificar((await Get("/api/compras", "token.invalido.firma")).Estado == HttpStatusCode.Unauthorized, "S2: token inválido → 401");
        Verificar((await Get("/api/compras", Token("cobrador-publico", RolIngreso.Cobrador))).Estado == HttpStatusCode.Forbidden,
            "S2: un cobrador no consulta compras de pasajeros → 403");
        Verificar((await Get("/api/compras", Token("admin-publico", RolIngreso.Administrador))).Estado == HttpStatusCode.Forbidden,
            "S2: un administrador no consulta compras de pasajeros → 403");
        Verificar(repo.Consultas == 0, "S2: los 401/403 no llegan al repositorio");

        var (estado1, cuerpo1) = await Get("/api/compras", Token(Pasajero1, RolIngreso.Pasajero));
        using (var json = JsonDocument.Parse(cuerpo1))
        {
            var compras = json.RootElement;
            var primera = compras[0];
            var ticket = primera.GetProperty("tickets")[1];
            Verificar(estado1 == HttpStatusCode.OK && compras.GetArrayLength() == 2
                && primera.GetProperty("compraId").GetString() == "CO-2"
                && primera.GetProperty("estadoPago").GetString() == "aprobado"
                && primera.GetProperty("importeTotal").GetDecimal() == 300m
                && primera.GetProperty("origenNombre").GetString() == "Ombúes"
                && ticket.GetProperty("estado").GetString() == "sinUsar"
                && ticket.GetProperty("numeroAsiento").GetInt32() == 7
                && ticket.GetProperty("qrOpaco").GetString()!.Length == 64,
                "S1: pasajero → 200 con sus compras y tickets (JSON camelCase, enums como texto)");
        }
        Verificar(!cuerpo1.Contains("CO-9") && !cuerpo1.Contains("TI-9") && !cuerpo1.Contains("IC-") && !cuerpo1.Contains(Pasajero1),
            "S2: la respuesta no incluye compras ajenas ni IDs internos de intento o usuario");

        var (estado2, cuerpo2) = await Get($"/api/compras?usuarioId={Pasajero1}&pasajero={Pasajero1}", Token(Pasajero2, RolIngreso.Pasajero));
        Verificar(estado2 == HttpStatusCode.OK && cuerpo2.Contains("CO-9") && !cuerpo2.Contains("CO-1") && !cuerpo2.Contains("CO-2")
            && repo.UltimoPasajeroConsultado == Pasajero2,
            "S2: pedir compras ajenas por parámetro no tiene efecto: el dueño sale solo del token");
        Verificar((await Get($"/api/compras/CO-1", Token(Pasajero2, RolIngreso.Pasajero))).Estado == HttpStatusCode.NotFound,
            "S2: no existe consulta por id que exponga una compra ajena → 404");

        Verificar((await Get("/api/compras", Token(PasajeroInactivo, RolIngreso.Pasajero))).Estado == HttpStatusCode.Unauthorized,
            "S2: una cuenta que no es un pasajero activo → 401");

        repo.FallarCon = new InvalidOperationException("detalle interno de la base");
        var (estado500, cuerpo500) = await Get("/api/compras", Token(Pasajero1, RolIngreso.Pasajero));
        Verificar(estado500 == HttpStatusCode.InternalServerError && !cuerpo500.Contains("detalle interno"),
            "Error inesperado → 500 genérico, sin detalle interno");
    }
    finally
    {
        await app.StopAsync();
    }
});

// ---------- SQL generado (sin conexión) ----------
await Caso("sql", () =>
{
    using var contexto = new API_Berruti.Data.BerrutiDbContext(new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<API_Berruti.Data.BerrutiDbContext>()
        .UseMySQL("server=localhost;port=3306;database=berrutilocal;user=berruti_app;password=sin-conexion").Options);
    var sqlCompras = ComprasPasajeroRepository.ConsultaCompras(contexto, "US-1").ToQueryString();
    Verificar(sqlCompras.Contains("`intento_compra`") && sqlCompras.Contains("`usuario_id` = 'US-1'") && sqlCompras.Contains("`compra`")
        && sqlCompras.Contains("`pago`") && sqlCompras.Contains("`estado`"),
        "S2: la consulta de compras filtra por intento_compra.usuario_id y une compra y pago");
    var sqlTickets = ComprasPasajeroRepository.ConsultaTickets(contexto, "US-1").ToQueryString();
    Verificar(sqlTickets.Contains("`usuario_id` = 'US-1'") && sqlTickets.Contains("`compra_servicio`") && sqlTickets.Contains("`ticket`")
        && sqlTickets.Contains("`tramo_intento_compra`") && sqlTickets.Contains("`qr_opaco`"),
        "S2: la consulta de tickets filtra por el mismo dueño y une ticket, compra_servicio y tramo_intento_compra");
    return Task.CompletedTask;
});

// ---------- contrato estático ----------
Verificar(typeof(ComprasController).GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), false)
    .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>().SingleOrDefault()?.Roles == "Pasajero",
    "S2: ComprasController exige el rol Pasajero");

Console.WriteLine($"{comprobaciones - fallos}/{comprobaciones} PASS");
return fallos == 0 ? 0 : 1;

// ---------- dobles ----------
sealed class RelojPrueba(DateTime inicial) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(inicial.Ticks, TimeSpan.Zero);
}

// Emula la consulta real: el dueño se decide dentro del «repositorio» a partir de la identidad recibida.
sealed class FakeComprasRepository : IComprasPasajeroRepository
{
    private readonly List<(string Propietario, CompraPasajeroRegistro Compra)> _compras = [];
    private readonly List<(string Propietario, TicketCompraRegistro Ticket)> _tickets = [];
    public HashSet<string> Inactivos { get; } = [];
    public int Consultas { get; private set; }
    public string? UltimoPasajeroConsultado { get; private set; }
    public Exception? FallarCon { get; set; }

    public void Agregar(string propietario, CompraPasajeroRegistro compra, params TicketRegistro[] tickets)
    {
        _compras.Add((propietario, compra));
        foreach (var ticket in tickets) _tickets.Add((propietario, new TicketCompraRegistro(compra.IntentoId, ticket)));
    }

    public Task<ComprasPasajeroLectura> ListarDePasajeroAsync(string identificadorPublico, CancellationToken cancellationToken = default)
    {
        Consultas++;
        UltimoPasajeroConsultado = identificadorPublico;
        if (FallarCon is not null) return Task.FromException<ComprasPasajeroLectura>(FallarCon);
        if (Inactivos.Contains(identificadorPublico))
            return Task.FromException<ComprasPasajeroLectura>(new UnauthorizedAccessException("La identidad no corresponde a un pasajero activo."));
        return Task.FromResult(new ComprasPasajeroLectura(
            _compras.Where(c => c.Propietario == identificadorPublico).Select(c => c.Compra).ToList(),
            _tickets.Where(t => t.Propietario == identificadorPublico).Select(t => t.Ticket).ToList()));
    }
}

// FIN-044: la autenticación consulta la versión de credencial; estas cuentas ficticias nunca restablecieron su contraseña.
sealed class VersionesSinCambios : API_Berruti.Repositories.Authentication.IVersionesCredencialRepository
{
    public Task<int?> ConsultarAsync(string identificadorPublico, CancellationToken cancellationToken) => Task.FromResult<int?>(0);
}
