using API_Berruti.Controllers.Operational;
using API_Berruti.Data;
using API_Berruti.DTOs.Authentication;
using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Authentication;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Repositories.Operational;
using API_Berruti.Security.Authentication;
using API_Berruti.Services.Identifiers;
using API_Berruti.Services.Operational;
using API_Berruti.Services.Vehiculos;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

// FIN-002 T7 (S4, S7, S9): comprobaciones contra MySQL real de la reasignación de vehículo de una salida frente a la compra
// de asientos. Usa SOLO la base de prueba dedicada de compras (berruticomprastests / berruti_purchase_test, loopback, la misma
// pareja que MySqlPurchase y MySqlAbonos), ya preparada con `tests/MySqlPurchase --prepare`. Si se preparó antes de la
// migración VehiculosAsientos, `--prepare` de este proyecto aplica solo esa migración pendiente. Escribe filas de prueba con
// sufijos únicos que se conservan: no hay limpieza. Sin los dos flags no se lee ninguna variable ni se abre ninguna conexión.
const string uso = "Sin argumentos o --plan: solo muestra el plan. --prepare --allow-test-db-writes aplica solo la migración pendiente VehiculosAsientos a la base de prueba dedicada ya preparada. --run --allow-test-db-writes ejecuta las comprobaciones. Variables: BERUTI_MYSQL_PURCHASE_TEST_CONNECTION, DemoSeed__Contrasena.";
const string MensajeGenerico = "No se pudo guardar porque otra operación está usando el mismo dato. Volvé a intentarlo.";
const int IteracionesPorOrden = 10;

if (args.Length == 0 || args.SequenceEqual(["--plan"]))
{
    Console.WriteLine("PLANNED ONLY: no environment secrets read, DbContext created, SQL executed, or tests run.");
    Console.WriteLine("--prepare would apply only the pending migration VehiculosAsientos (refuses otherwise; never drops or cleans).");
    Console.WriteLine("--run would check, with a fresh DbContext per concurrent task and the production EsperaBloqueoInterceptor:");
    Console.WriteLine("  1. a lock wait on the salida row makes SalidasController.CambiarVehiculo return 409 with the generic message after ~3 s, leaving VE-46 and 46 seats;");
    Console.WriteLine($"  2. {IteracionesPorOrden} races per start order (purchase first / reassignment first) between a seat purchase and a change VE-46 -> VE-22 on fresh salidas whose seats 1..22 are held, so the purchase gets seat 23 or loses;");
    Console.WriteLine("  3. an expired hold on seat 40 blocks the change to VE-22 with 409 naming seat 40 and changes nothing.");
    Console.WriteLine(uso);
    return 0;
}
var preparar = args.SequenceEqual(["--prepare", "--allow-test-db-writes"]);
var ejecutar = args.SequenceEqual(["--run", "--allow-test-db-writes"]);
if (!preparar && !ejecutar)
{
    Console.Error.WriteLine("REFUSED: choose exactly --prepare or --run together with --allow-test-db-writes before configuration is read.");
    Console.Error.WriteLine(uso);
    return 2;
}

try
{
    if (preparar)
    {
        await PrepareAsync();
        return 0;
    }
    await RunAsync();
    Console.WriteLine("MySQL vehicle reassignment checks passed. Test rows were intentionally retained.");
    return 0;
}
catch (HarnessFailure ex)
{
    Console.Error.WriteLine($"FAILED: {ex.Message}");
    return 1;
}
catch (Exception ex)
{
    // Only the MySQL error number and SQLSTATE are printed (never the message): enough to tell access denied,
    // unknown database or connection refused apart without exposing credentials or fixture data.
    var codigo = ex is MySql.Data.MySqlClient.MySqlException mysql ? $" (MySQL error {mysql.Number}, SQLSTATE {mysql.SqlState ?? "n/a"})" : "";
    Console.Error.WriteLine($"FAILED: unexpected {ex.GetType().Name}{codigo}; details omitted to protect fixture data and credentials.");
    return 1;
}

static string ConexionValidada()
{
    var raw = Environment.GetEnvironmentVariable("BERUTI_MYSQL_PURCHASE_TEST_CONNECTION");
    if (string.IsNullOrWhiteSpace(raw)) throw new HarnessFailure("missing BERUTI_MYSQL_PURCHASE_TEST_CONNECTION");
    try { return ConfiguracionAutenticacion.ValidarConexion(raw, "PurchaseTests").ConnectionString; }
    catch { throw new HarnessFailure("connection must match the dedicated loopback purchase-test tuple"); }
}

// Igual que el registro de la API: el interceptor de producción baja la espera de bloqueo de sesión a 3 s.
static BerrutiDbContext Crear(string conexion) =>
    new(new DbContextOptionsBuilder<BerrutiDbContext>().UseMySQL(conexion).AddInterceptors(new EsperaBloqueoInterceptor()).Options);

static async Task VerificarIdentidadAsync(BerrutiDbContext contexto)
{
    await contexto.Database.OpenConnectionAsync();
    await using var comando = contexto.Database.GetDbConnection().CreateCommand();
    comando.CommandText = "SELECT DATABASE(), CURRENT_USER()";
    await using var lector = await comando.ExecuteReaderAsync();
    Verificar(await lector.ReadAsync(), "identity query returns a row");
    Verificar(lector.GetString(0) == "berruticomprastests" && lector.GetString(1).Split('@')[0].Equals("berruti_purchase_test", StringComparison.OrdinalIgnoreCase),
        "connected to the dedicated non-root test database");
}

// Solo aplica la migración de este corte (VehiculosAsientos) sobre una base ya preparada: ni crea esquema desde cero ni toca
// otras migraciones.
static async Task PrepareAsync()
{
    await using var contexto = Crear(ConexionValidada());
    await VerificarIdentidadAsync(contexto);
    var aplicadas = (await contexto.Database.GetAppliedMigrationsAsync()).ToList();
    var pendientes = (await contexto.Database.GetPendingMigrationsAsync()).ToList();
    if (aplicadas.Count == 0)
        throw new HarnessFailure("prepare refused: the database has no applied migrations; run tests/MySqlPurchase --prepare on a fresh empty database first (it applies every migration)");
    if (pendientes.Count == 0)
    {
        Console.WriteLine("Nothing to prepare: no pending migrations (VehiculosAsientos is already applied).");
        return;
    }
    // Lista cerrada: lo pendiente debe ser exactamente [VehiculosAsientos]; cualquier otra migración pendiente se rehúsa.
    var nombres = pendientes.Select(m => m[(m.IndexOf('_') + 1)..]).ToArray();
    if (!nombres.SequenceEqual(["VehiculosAsientos"]))
        throw new HarnessFailure("prepare refused: the only pending migration allowed is VehiculosAsientos; no cleanup was attempted");
    await contexto.Database.MigrateAsync();
    Console.WriteLine($"Applied pending migration {string.Join(", ", nombres)}. No password, token, connection string, or QR value was printed.");
}

static async Task RunAsync()
{
    var conexion = ConexionValidada();
    var password = Environment.GetEnvironmentVariable("DemoSeed__Contrasena");
    if (string.IsNullOrWhiteSpace(password)) throw new HarnessFailure("missing DemoSeed__Contrasena");
    await using (var contexto = Crear(conexion))
    {
        await VerificarIdentidadAsync(contexto);
        Verificar(!(await contexto.Database.GetPendingMigrationsAsync()).Any() && (await contexto.Database.GetAppliedMigrationsAsync()).Any(),
            "all migrations, including VehiculosAsientos, are applied (run --prepare if not)");
        Verificar(await contexto.Vehiculos.CountAsync(v => v.Id == "VE-22" || v.Id == "VE-28" || v.Id == "VE-46") == 3, "vehicles VE-22, VE-28 and VE-46 exist");
        Verificar(await contexto.Contadores.CountAsync(c => c.Prefijo == "SA-" || c.Prefijo == "IC-") == 2, "SA- and IC- identifier counters exist (prepared by MySqlPurchase)");
    }

    var f = await Fixture.CrearAsync(conexion, password);
    await EsperaDeBloqueoAsync(f);
    await CarreraAsync(f, comprasPrimero: true);
    await CarreraAsync(f, comprasPrimero: false);
    await RetencionVencidaAsync(f);
}

// ---------- 1. Espera de bloqueo sobre la fila de la salida (S9) ----------
static async Task EsperaDeBloqueoAsync(Fixture f)
{
    var salidaId = await f.CrearSalidaAsync("VE-46");
    await using var contextoA = Crear(f.Conexion);
    await using var transaccionA = await contextoA.Database.BeginTransactionAsync();
    await using (var bloqueo = contextoA.Database.GetDbConnection().CreateCommand())
    {
        bloqueo.Transaction = transaccionA.GetDbTransaction();
        bloqueo.CommandText = "SELECT fecha FROM salida WHERE salida_id = @id FOR UPDATE";
        var p = bloqueo.CreateParameter();
        p.ParameterName = "@id";
        p.Value = salidaId;
        bloqueo.Parameters.Add(p);
        Verificar(await bloqueo.ExecuteScalarAsync() is not null, "connection A holds FOR UPDATE on the salida row");
    }
    var sostener = Task.Delay(TimeSpan.FromSeconds(5)); // A conserva el bloqueo ~5 s
    var reloj = System.Diagnostics.Stopwatch.StartNew();
    var intento = await CambiarAsync(f.Conexion, salidaId, "VE-28").ContinueWith(t => t); // nunca lanza: la tarea se inspecciona abajo
    reloj.Stop();
    Verificar(intento.IsCompletedSuccessfully, "the reassignment under a lock wait returns a result instead of throwing (no 500)");
    var r = intento.Result;
    Verificar(r.Estado == 409 && r.Mensaje == MensajeGenerico, "the lock wait yields 409 with the generic message");
    Verificar(reloj.Elapsed > TimeSpan.FromSeconds(2.5) && reloj.Elapsed < TimeSpan.FromSeconds(4.5),
        $"the reassignment gave up after about 3 s (observed {reloj.Elapsed.TotalSeconds:F1} s)");
    await sostener;
    await transaccionA.RollbackAsync();
    var estado = await f.LeerAsync(salidaId);
    Verificar(estado.Vehiculo == "VE-46" && estado.Asientos.Count == 46 && estado.Capacidades.SequenceEqual([46]),
        "after the timeout the salida still has VE-46, 46 seats and capacity 46");
}

// ---------- 2. Carrera compra vs. reasignación a VE-22 (S4, S9) ----------
// Diseño: cada iteración usa una salida nueva de 46 asientos (VE-46) en la que los asientos 1..22 ya están retenidos por un
// intento vigente (conservan el cambio a VE-22 posible: existen en el plano de 22). La selección automática de la compra
// elige el menor asiento libre, o sea el 23, que NO existe en VE-22. Entonces compite una compra real
// (IntentosCompraRepository.CrearAsync) contra CambiarVehiculo(VE-22):
//   - gana la compra: retiene el 23 y la reasignación debe devolver 409 (vehículo incompatible) y dejar VE-46 con 46 asientos;
//   - gana la reasignación: la salida pasa a VE-22 con 22 asientos y la compra no encuentra asiento (AsientoNoDisponibleException)
//     y no deja retención; nunca puede quedar una retención sobre un asiento que ya no existe.
// Cada tarea usa su propio BerrutiDbContext y se compite en las dos órdenes de arranque (compra primero / reasignación
// primero) con un desfase de 0..16 ms para recorrer solapamientos distintos.
// Exception chain as types and MySQL error numbers only (no messages, so no data or credentials are printed).
static string Diagnostico(Exception e)
{
    var partes = new List<string>();
    for (var actual = e; actual is not null; actual = actual.InnerException)
        partes.Add(actual is MySql.Data.MySqlClient.MySqlException m ? $"{actual.GetType().Name}#{m.Number}" : actual.GetType().Name);
    // Production frames (method + line) and the throwing method locate the fault without printing any data.
    var marcos = (e.StackTrace ?? "").Split('\n').Select(l => l.Trim())
        .Where(l => l.Contains("API_Berruti")).Take(4)
        .Select(l => l.Replace("at ", "").Split(" in ")[0] + (l.Contains(":line ") ? ":" + l[(l.LastIndexOf(":line ") + 6)..] : ""));
    return string.Join(" <- ", partes) + $" thrown by {e.TargetSite?.DeclaringType?.Name}.{e.TargetSite?.Name}" + " | " + string.Join(" < ", marcos);
}

static async Task CarreraAsync(Fixture f, bool comprasPrimero)
{
    var orden = comprasPrimero ? "purchase first" : "reassignment first";
    int cambios = 0, rechazos = 0;
    for (var i = 0; i < IteracionesPorOrden; i++)
    {
        var (salidaId, servicioId) = await f.CrearSalidaConServicioAsync("VE-46");
        await f.SembrarRetencionesAsync(salidaId, servicioId, Enumerable.Range(1, 22), DateTime.UtcNow.AddMinutes(30));
        var desfase = TimeSpan.FromMilliseconds(i % 5 * 4);
        var inicio = new TaskCompletionSource();
        async Task<T> Despues<T>(Func<Task<T>> accion, bool conDesfase)
        {
            await inicio.Task;
            if (conDesfase && desfase > TimeSpan.Zero) await Task.Delay(desfase);
            return await accion();
        }
        var compra = Task.Run(() => Despues(async () =>
        {
            try { await f.ComprarAsync(servicioId); return (Exception?)null; }
            catch (Exception e) { return e; }
        }, !comprasPrimero));
        var cambio = Task.Run(() => Despues(() => CambiarAsync(f.Conexion, salidaId, "VE-22"), comprasPrimero));
        inicio.SetResult();
        var errorCompra = await compra;
        var resultado = await cambio.ContinueWith(t => t);
        Verificar(resultado.IsCompletedSuccessfully, $"{orden} #{i + 1}: the reassignment returned a result without an unhandled exception"
            + (resultado.Exception is { } fallo
                ? $" [got {Diagnostico(fallo.InnerException ?? fallo)}; purchase: {(errorCompra is null ? "success" : Diagnostico(errorCompra))}]"
                : ""));
        var r = resultado.Result;
        Verificar(errorCompra is null or AsientoNoDisponibleException, $"{orden} #{i + 1}: the purchase either succeeded or lost with AsientoNoDisponible (observed {errorCompra?.GetType().Name ?? "success"})");
        Verificar(r.Estado is 200 or 409, $"{orden} #{i + 1}: the reassignment answered 200 or 409 (observed {r.Estado})");

        var estado = await f.LeerAsync(salidaId);
        var esperado = r.Estado == 200 ? 22 : 46;
        Verificar(estado.Vehiculo == $"VE-{esperado}", $"{orden} #{i + 1}: the salida vehicle matches the reassignment answer");
        Verificar(estado.Asientos.Count == esperado && estado.Asientos.Order().SequenceEqual(Enumerable.Range(1, esperado)),
            $"{orden} #{i + 1}: asiento_salida holds exactly the {esperado} seats of the vehicle");
        Verificar(estado.Capacidades.SequenceEqual([esperado]), $"{orden} #{i + 1}: servicio.capacidad equals the vehicle seat count ({esperado})");
        Verificar(estado.Retenciones.All(estado.Asientos.Contains), $"{orden} #{i + 1}: every hold_asiento row of the salida points to an existing seat");
        if (r.Estado == 200)
        {
            cambios++;
            Verificar(estado.Retenciones.All(n => n <= 22) && errorCompra is AsientoNoDisponibleException,
                $"{orden} #{i + 1}: reassignment won; every hold is on a seat <= 22 and the purchase left no hold");
        }
        else
        {
            rechazos++;
            Verificar(errorCompra is null && estado.Retenciones.Contains(23),
                $"{orden} #{i + 1}: reassignment rejected only because the purchase kept seat 23");
        }
    }
    Console.WriteLine($"INFO: {orden}: {cambios} reassignments won, {rechazos} lost to a purchase.");
}

// ---------- 3. Retención vencida sobre el asiento 40 (S7) ----------
static async Task RetencionVencidaAsync(Fixture f)
{
    var (salidaId, servicioId) = await f.CrearSalidaConServicioAsync("VE-46");
    await f.SembrarRetencionesAsync(salidaId, servicioId, [40], DateTime.UtcNow.AddMinutes(-30));
    var r = await CambiarAsync(f.Conexion, salidaId, "VE-22");
    Verificar(r.Estado == 409 && r.Mensaje is not null && r.Mensaje.Contains("asientos 40 "), "an expired hold on seat 40 blocks the change to VE-22 with 409 naming seat 40");
    var intacto = await f.LeerAsync(salidaId);
    Verificar(intacto.Vehiculo == "VE-46" && intacto.Asientos.Count == 46 && intacto.Capacidades.SequenceEqual([46]) && intacto.Retenciones.SequenceEqual([40]),
        "the rejected change left VE-46, 46 seats, capacity 46 and the expired hold untouched");
    var control = await CambiarAsync(f.Conexion, salidaId, "VE-42");
    var tras = await f.LeerAsync(salidaId);
    Verificar(control.Estado == 200 && tras.Vehiculo == "VE-42" && tras.Asientos.Count == 42 && tras.Capacidades.SequenceEqual([42]) && tras.Retenciones.SequenceEqual([40]),
        "control: VE-42 still contains seat 40, so that change is accepted and the expired hold is kept");
}

// Llama a SalidasController.CambiarVehiculo (controlador → servicio → repositorio) con su propio DbContext.
static async Task<ResultadoCambio> CambiarAsync(string conexion, string salidaId, string vehiculoId)
{
    await using var contexto = Crear(conexion);
    var controlador = new SalidasController(new SalidasService(new SalidasRepository(contexto)));
    var accion = await controlador.CambiarVehiculo(salidaId, new CambioVehiculoDto { VehiculoId = vehiculoId });
    return accion.Result switch
    {
        OkObjectResult => new ResultadoCambio(200, null),
        ConflictObjectResult c => new ResultadoCambio(409, c.Value as string),
        IStatusCodeActionResult s => new ResultadoCambio(s.StatusCode ?? 0, null),
        _ => new ResultadoCambio(0, null)
    };
}

static void Verificar(bool condicion, string afirmacion)
{
    if (!condicion) throw new HarnessFailure(afirmacion);
    Console.WriteLine($"PASS: {afirmacion}");
}

sealed record ResultadoCambio(int Estado, string? Mensaje);

sealed record EstadoSalida(string? Vehiculo, List<int> Asientos, List<int> Capacidades, List<int> Retenciones);

sealed class Fixture
{
    public required string Conexion { get; init; }
    public required string P1 { get; init; }
    public required string P2 { get; init; }
    public required string TramoId { get; init; }
    public required string PasajeroId { get; init; }
    public required string PasajeroPublico { get; init; }

    public static async Task<Fixture> CrearAsync(string conexion, string password)
    {
        var sufijo = Guid.NewGuid().ToString("N")[..12];
        await using var contexto = Crear(conexion);
        var paradas = new[] { "Vehiculos A " + sufijo, "Vehiculos B " + sufijo }.Select(n => new Parada { Nombre = n }).ToArray();
        contexto.Paradas.AddRange(paradas);
        var tramo = new Tramo { OrigenId = paradas[0].Id, DestinoId = paradas[1].Id };
        contexto.Tramos.Add(tramo);
        await contexto.SaveChangesAsync();

        var cuentas = new CuentasRepository(contexto, new ContadoresRepository(contexto, new Correlativo()), new PasswordHasher<Usuario>());
        var rol = await contexto.Roles.FirstOrDefaultAsync(r => r.Nombre == nameof(RolIngreso.Pasajero)) ?? await cuentas.CrearRolAsync(RolIngreso.Pasajero);
        var usuario = await cuentas.CrearUsuarioAsync("Prueba", $"pasajero.vehiculos.{sufijo}@example.test", password, rol.Identificador);
        return new Fixture
        {
            Conexion = conexion, P1 = paradas[0].Id, P2 = paradas[1].Id, TramoId = tramo.Id,
            PasajeroId = usuario.Identificador, PasajeroPublico = usuario.IdentificadorPublico
        };
    }

    public async Task<string> CrearSalidaAsync(string vehiculoId) => (await CrearSalidaConServicioAsync(vehiculoId)).SalidaId;

    // Salida con su vehículo, paradas ordenadas 1 (P1) y 2 (P2), los asientos de InventarioSalida y un servicio de asignación automática.
    public async Task<(string SalidaId, string ServicioId)> CrearSalidaConServicioAsync(string vehiculoId)
    {
        await using var contexto = Crear(Conexion);
        await using var transaccion = await contexto.Database.BeginTransactionAsync();
        var contadores = new ContadoresRepository(contexto, new Correlativo());
        var vehiculo = await contexto.Vehiculos.AsNoTracking().SingleAsync(v => v.Id == vehiculoId);
        var salida = new Salida { Id = await contadores.IncrementarAsync("SA-"), Fecha = DateOnly.FromDateTime(DateTime.UtcNow), VehiculoId = vehiculoId };
        var hora = DateTime.UtcNow.Date.AddHours(23);
        var servicio = new Servicio
        {
            TramoId = TramoId, Salida = hora, Llegada = hora.AddHours(1), Capacidad = vehiculo.CantidadAsientos,
            PoliticaAsiento = PoliticaAsiento.AsignacionAutomatica, SalidaId = salida.Id, OrdenEmbarque = 1, OrdenDesembarque = 2
        };
        contexto.Salidas.Add(salida);
        contexto.ParadasSalida.AddRange(new ParadaSalida { SalidaId = salida.Id, Orden = 1, ParadaId = P1 }, new ParadaSalida { SalidaId = salida.Id, Orden = 2, ParadaId = P2 });
        contexto.AsientosSalida.AddRange(InventarioSalida.CrearAsientos(salida, vehiculo));
        contexto.Servicios.Add(servicio);
        await contexto.SaveChangesAsync();
        await transaccion.CommitAsync();
        return (salida.Id, servicio.Id);
    }

    // Un intento con un tramo y una retención por asiento (orden 1..n), con el vencimiento indicado; sirve para vigentes y vencidas.
    public async Task SembrarRetencionesAsync(string salidaId, string servicioId, IEnumerable<int> asientos, DateTime venceUtc)
    {
        await using var contexto = Crear(Conexion);
        await using var transaccion = await contexto.Database.BeginTransactionAsync();
        var contadores = new ContadoresRepository(contexto, new Correlativo());
        var servicio = await contexto.Servicios.AsNoTracking().SingleAsync(s => s.Id == servicioId);
        var intento = new IntentoCompra { Id = await contadores.IncrementarAsync("IC-"), UsuarioId = PasajeroId, CreadoUtc = Truncar(venceUtc.AddMinutes(-15)), HoldVenceUtc = Truncar(venceUtc) };
        contexto.IntentosCompra.Add(intento);
        var orden = 0;
        foreach (var asiento in asientos)
        {
            orden++;
            contexto.TramosIntentoCompra.Add(new TramoIntentoCompra
            {
                IntentoId = intento.Id, Orden = orden, ServicioId = servicioId, TramoId = TramoId, OrigenId = P1, OrigenNombre = "Vehiculos A",
                DestinoId = P2, DestinoNombre = "Vehiculos B", Salida = servicio.Salida, Llegada = servicio.Llegada, Importe = 100m,
                PoliticaAsiento = PoliticaAsiento.AsignacionAutomatica, NumeroAsiento = asiento, SalidaId = salidaId, OrdenEmbarque = 1, OrdenDesembarque = 2
            });
            contexto.HoldsAsiento.Add(new HoldAsiento { IntentoId = intento.Id, Orden = orden, SalidaId = salidaId, NumeroAsiento = asiento, OrdenEmbarque = 1, OrdenDesembarque = 2 });
        }
        await contexto.SaveChangesAsync();
        await transaccion.CommitAsync();
    }

    // Camino de producción de la compra: IntentosCompraRepository.CrearAsync con un itinerario de un tramo y asiento automático.
    public async Task ComprarAsync(string servicioId)
    {
        await using var contexto = Crear(Conexion);
        var repositorio = new IntentosCompraRepository(contexto, new ContadoresRepository(contexto, new Correlativo()), new ParametrosCompra { HoldMinutos = 15 }, TimeProvider.System);
        var actual = (await repositorio.BuscarServiciosAsync([servicioId])).Single();
        var itinerario = new ItinerarioDto
        {
            Salida = actual.Servicio.Salida, Llegada = actual.Servicio.Llegada, PrecioTotal = 100m,
            Tramos =
            [
                new TramoItinerarioDto
                {
                    Orden = 1, ServicioId = servicioId, TramoId = actual.Servicio.TramoId, Origen = new ParadaDto { Id = P1, Nombre = "Vehiculos A" },
                    Destino = new ParadaDto { Id = P2, Nombre = "Vehiculos B" }, Salida = actual.Servicio.Salida, Llegada = actual.Servicio.Llegada,
                    Importe = 100m, PoliticaAsiento = PoliticaAsiento.AsignacionAutomatica
                }
            ]
        };
        await repositorio.CrearAsync(PasajeroPublico, itinerario);
    }

    public async Task<EstadoSalida> LeerAsync(string salidaId)
    {
        await using var contexto = Crear(Conexion);
        var vehiculo = await contexto.Salidas.AsNoTracking().Where(s => s.Id == salidaId).Select(s => s.VehiculoId).SingleAsync();
        var asientos = await contexto.AsientosSalida.AsNoTracking().Where(a => a.SalidaId == salidaId).Select(a => a.NumeroAsiento).ToListAsync();
        var capacidades = await contexto.Servicios.AsNoTracking().Where(s => s.SalidaId == salidaId && s.PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica).Select(s => s.Capacidad).ToListAsync();
        var retenciones = await contexto.HoldsAsiento.AsNoTracking().Where(h => h.SalidaId == salidaId).Select(h => h.NumeroAsiento).ToListAsync();
        return new EstadoSalida(vehiculo, asientos, capacidades, retenciones);
    }

    private static DateTime Truncar(DateTime utc) => DateTime.SpecifyKind(new DateTime(utc.Ticks - utc.Ticks % 10, DateTimeKind.Utc), DateTimeKind.Utc);

    private static BerrutiDbContext Crear(string conexion) =>
        new(new DbContextOptionsBuilder<BerrutiDbContext>().UseMySQL(conexion).AddInterceptors(new EsperaBloqueoInterceptor()).Options);
}

sealed class HarnessFailure(string message) : Exception(message);
