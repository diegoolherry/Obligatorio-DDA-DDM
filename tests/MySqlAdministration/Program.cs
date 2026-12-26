using API_Berruti.Data;
using API_Berruti.Services.Authentication;
using Microsoft.Extensions.Configuration;
using API_Berruti.Models.Administration;
using API_Berruti.DTOs.Authentication;
using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Authentication;
using API_Berruti.Repositories.Administration;
using API_Berruti.DTOs.Catalogo;
using API_Berruti.Models.Catalogo;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Repositories.Catalogo;
using API_Berruti.Repositories.Operational;
using API_Berruti.Security.Authentication;
using API_Berruti.Services.Catalogo;
using API_Berruti.Services.Operational;
using API_Berruti.Services.Identifiers;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;

// MVP-007-02 (#161): comprobaciones contra MySQL real de UsuariosAdministracionRepository.AsignarRolAsync (auditoría atómica,
// idempotencia sin auditoría, regla del último administrador y actor inexistente). Usa SOLO la base de prueba dedicada de
// compras (berruticomprastests / berruti_purchase_test, loopback), la misma pareja que MySqlAbonos. Esa base ya debe estar
// preparada con `tests/MySqlPurchase --prepare`; si se preparó antes de la migración AuditoriaAdministrativa, `--prepare` de
// este proyecto aplica solo esa migración pendiente. Escribe filas de prueba (GUID aislado) que se conservan: no hay limpieza.
// Sin los dos flags no se lee ninguna variable ni se abre ninguna conexión.
const string uso = "Sin argumentos o --plan: solo muestra el plan. --prepare --allow-test-db-writes aplica solo las migraciones pendientes AuditoriaAdministrativa, CorreoSaliente, RecuperacionContrasena y/o VendedoresAgencias (en ese orden) a la base de prueba dedicada ya preparada. --run --allow-test-db-writes ejecuta las comprobaciones. Variables: BERUTI_MYSQL_PURCHASE_TEST_CONNECTION, DemoSeed__Contrasena.";

if (args.Length == 0 || args.SequenceEqual(["--plan"]))
{
    Console.WriteLine("PLANNED ONLY: no environment secrets read, DbContext created, SQL executed, or tests run.");
    Console.WriteLine("Cases: (a) same role writes no audit and CambioRealizado=false; (b) a real change persists usuario_rol and exactly one audit row with the correct actor/accion/target;");
    Console.WriteLine("       (c) removing the last Administrador is rejected (UltimoAdministradorException) and leaves usuario_rol and audit unchanged; (c2) demoting an Administrador is allowed while another exists;");
    Console.WriteLine("       (d) a missing actor is rejected (ActorAdministrativoInexistenteException) and leaves data unchanged; (e) an unknown role is rejected (RolNoDisponibleException) and leaves data unchanged;");
    Console.WriteLine("       (f) two concurrent role changes on the same user leave exactly one membership, audit rows matching the successful changes, and no unexpected exception type (repeated);");
    Console.WriteLine("       (g) two concurrent demotions of the only two Administrador users leave at least one Administrador; the loser gets UltimoAdministradorException or AsignacionRolConcurrenteException and leaves no audit row (repeated; other admins are temporarily demoted and restored in finally);");
    Console.WriteLine("       (h) MVP-007-08 (#165): creating and updating a parada and a tramo through the real repositories and services writes the entity and exactly one audit row each (actor/accion/recurso/target checked); with a missing actor ActorAdministrativoInexistenteException is thrown and no entity or audit row is written (row counts before/after).");
    Console.WriteLine("       (i) MVP-007-09 (#166): generation through the real GeneracionServiciosService and GeneracionServiciosRepository (isolated catalog: GUID paradas/bloque/ruta/salida and a date range in 2099) writes the new tramos, servicios and salida and exactly one audit row per new tramo and per new servicio (actor/accion/recurso/target checked);");
    Console.WriteLine("       repeating the same generation writes no new audit row and leaves the SA- counter unchanged; a missing actor throws ActorAdministrativoInexistenteException and rolls back everything (no salida, servicio, tramo or audit row written and the SA- counter unchanged); a null actor (local reset) generates without audit rows.");
    Console.WriteLine("       (j) MVP-007-10: deleting a tramo, a servicio and a tarifa through the real repositories and services removes the entity and writes exactly one audit row each (accion eliminar, recurso, target = id, actor, UTC date);");
    Console.WriteLine("       with a missing actor ActorAdministrativoInexistenteException is thrown, the entity is still present and the audit count is unchanged; deleting a tramo used by a servicio still fails with DbUpdateException (mapped to 409) and writes no audit row.");
    Console.WriteLine("       (k) MVP-007-10: creating, updating and deleting a feriado, an excepcion and a salida through the real CatalogoAdministracionService and CatalogoAdministracionRepository persists the change and writes exactly one audit row each (accion crear/actualizar/eliminar, recurso, target = yyyy-MM-dd or id, actor, UTC date);");
    Console.WriteLine("       an update with the stored values writes no audit row; with a missing actor ActorAdministrativoInexistenteException is thrown, the data is unchanged and the audit count is unchanged (also for the ExecuteDelete-based feriado/excepcion deletes); deleting an already inactive salida throws KeyNotFoundException (404) without audit.");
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
    Console.WriteLine("MySQL administration role checks passed. Test rows were intentionally retained.");
    return 0;
}
catch (HarnessFailure ex)
{
    Console.Error.WriteLine($"FAILED: {ex.Message}");
    return 1;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"FAILED: unexpected {ex.GetType().Name}; details omitted to protect fixture data and credentials.");
    return 1;
}

static string ConexionValidada()
{
    var raw = Environment.GetEnvironmentVariable("BERUTI_MYSQL_PURCHASE_TEST_CONNECTION");
    if (string.IsNullOrWhiteSpace(raw)) throw new HarnessFailure("missing BERUTI_MYSQL_PURCHASE_TEST_CONNECTION");
    try { return ConfiguracionAutenticacion.ValidarConexion(raw, "PurchaseTests").ConnectionString; }
    catch { throw new HarnessFailure("connection must match the dedicated loopback purchase-test tuple"); }
}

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

// Solo aplica la migración AuditoriaAdministrativa sobre una base ya preparada.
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
        Console.WriteLine("Nothing to prepare: no pending migrations (AuditoriaAdministrativa, CorreoSaliente, RecuperacionContrasena and VendedoresAgencias are already applied).");
        return;
    }
    var nombres = pendientes.Select(m => m[(m.IndexOf('_') + 1)..]).ToArray();
    // Lista cerrada: lo pendiente debe ser una secuencia contigua y en orden.
    string[] permitidas = ["AuditoriaAdministrativa", "CorreoSaliente", "RecuperacionContrasena", "VendedoresAgencias"];
    if (!Enumerable.Range(0, permitidas.Length).SelectMany(inicio => Enumerable.Range(1, permitidas.Length - inicio)
            .Select(largo => permitidas[inicio..(inicio + largo)])).Any(e => nombres.SequenceEqual(e)))
        throw new HarnessFailure("prepare refused: the only pending migrations allowed are AuditoriaAdministrativa, CorreoSaliente, RecuperacionContrasena and VendedoresAgencias (a contiguous run, in that order); no cleanup was attempted");
    await contexto.Database.MigrateAsync();
    Console.WriteLine($"Applied pending migrations {string.Join(", ", nombres)}. No password, token, or connection string was printed.");
}

static async Task RunAsync()
{
    var conexion = ConexionValidada();
    var password = Environment.GetEnvironmentVariable("DemoSeed__Contrasena");
    if (string.IsNullOrWhiteSpace(password)) throw new HarnessFailure("missing DemoSeed__Contrasena");
    await using (var contexto = Crear(conexion))
    {
        await VerificarIdentidadAsync(contexto);
        await using var comando = contexto.Database.GetDbConnection().CreateCommand();
        comando.CommandText = "SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'auditoria_administrativa'";
        Verificar(Convert.ToInt64(await comando.ExecuteScalarAsync()) == 1, "AuditoriaAdministrativa migration is applied (run --prepare if not)");
    }

    var f = await Fixture.CrearAsync(conexion, password);
    await IdempotenciaAsync(f);
    await CambioAuditadoAsync(f);
    await AdministradorAsync(f);
    await ActorInexistenteAsync(f);
    await RolDesconocidoAsync(f);
    await CambiosConcurrentesMismoUsuarioAsync(f);
    await DegradacionesConcurrentesUltimosAdministradoresAsync(f);
    await AuditoriaCatalogoAsync(f);
    await AuditoriaGeneracionAsync(f);
    await AuditoriaBorradosCatalogoAsync(f);
    await AuditoriaCalendarioYSalidasAsync(f);
    await IncrementoDuranteLaEsperaAsync(f);
    await RestablecimientoYCambioDeRolAsync(f);
    await IngresoDuranteCambioDeRolAsync(f);
    await AuditoriaEnTransaccionAbiertaAsync(f);
}

// (h) Paradas y tramos reales: la entidad y su auditoría se guardan juntas (un único SaveChanges) y, sin actor, no se escribe nada.
static async Task AuditoriaCatalogoAsync(Fixture f)
{
    var fecha = DateTime.UtcNow;
    var parada = await f.CatalogoAsync(c => new ParadasService(new ParadasRepository(c)).CrearAsync(new ParadaDto { Nombre = "Auditada A " + f.Sufijo, Latitud = -33m, Longitud = -58m }, f.AdminA.Publico, fecha));
    var otra = await f.CatalogoAsync(c => new ParadasService(new ParadasRepository(c)).CrearAsync(new ParadaDto { Nombre = "Auditada B " + f.Sufijo, Latitud = -34m, Longitud = -57m }, f.AdminA.Publico, fecha));
    var tercera = await f.CatalogoAsync(c => new ParadasService(new ParadasRepository(c)).CrearAsync(new ParadaDto { Nombre = "Auditada C " + f.Sufijo, Latitud = -35m, Longitud = -56m }, f.AdminA.Publico, fecha));
    var auditoriaParada = await f.AuditoriasCatalogoAsync("parada", parada.Id!);
    Verificar(auditoriaParada.Count == 1 && auditoriaParada[0].Accion == "crear" && auditoriaParada[0].ActorUsuarioId == f.AdminA.Id && auditoriaParada[0].FechaUtc.Kind == DateTimeKind.Utc,
        "(h) creating a parada through the real repository writes the parada and exactly one audit row (actor, accion crear)");
    Verificar(await f.ExisteAsync(c => c.Paradas.AnyAsync(p => p.Id == parada.Id)), "(h) the created parada is persisted");

    await f.CatalogoAsync(c => new ParadasService(new ParadasRepository(c)).ActualizarAsync(parada.Id!, new ParadaDto { Nombre = "Auditada A2 " + f.Sufijo, Latitud = -33.5m, Longitud = -58.5m }, f.AdminA.Publico, fecha));
    var tras = await f.AuditoriasCatalogoAsync("parada", parada.Id!);
    Verificar(tras.Count == 2 && tras.Count(a => a.Accion == "actualizar" && a.ActorUsuarioId == f.AdminA.Id) == 1
        && await f.ExisteAsync(c => c.Paradas.AnyAsync(p => p.Id == parada.Id && p.Nombre == "Auditada A2 " + f.Sufijo)),
        "(h) updating a parada persists the change and adds exactly one audit row");

    var tramo = await f.CatalogoAsync(c => new TramosService(new TramosRepository(c)).CrearAsync(new TramoDto { OrigenId = parada.Id!, DestinoId = otra.Id! }, f.AdminA.Publico, fecha));
    var auditoriaTramo = await f.AuditoriasCatalogoAsync("tramo", tramo.Id!);
    Verificar(auditoriaTramo.Count == 1 && auditoriaTramo[0].Accion == "crear" && auditoriaTramo[0].ActorUsuarioId == f.AdminA.Id
        && await f.ExisteAsync(c => c.Tramos.AnyAsync(t => t.Id == tramo.Id)),
        "(h) creating a tramo through the real repository writes the tramo and exactly one audit row");
    await f.CatalogoAsync(c => new TramosService(new TramosRepository(c)).ActualizarAsync(tramo.Id!, new TramoDto { OrigenId = parada.Id!, DestinoId = tercera.Id! }, f.AdminA.Publico, fecha));
    Verificar((await f.AuditoriasCatalogoAsync("tramo", tramo.Id!)).Count == 2
        && await f.ExisteAsync(c => c.Tramos.AnyAsync(t => t.Id == tramo.Id && t.DestinoId == tercera.Id)),
        "(h) updating a tramo persists the change and adds exactly one audit row");

    // Actor inexistente: no se escribe ni la entidad ni la auditoría (conteos antes y después).
    var inexistente = "actor-inexistente-" + Guid.NewGuid().ToString("N");
    var auditoriasAntes = await f.AuditoriasTotalesAsync();
    var paradasAntes = await f.ContarAsync(c => c.Paradas.CountAsync());
    var tramosAntes = await f.ContarAsync(c => c.Tramos.CountAsync());
    var e1 = await Capturar(() => f.CatalogoAsync(c => new ParadasService(new ParadasRepository(c)).CrearAsync(new ParadaDto { Nombre = "Sin actor " + f.Sufijo, Latitud = -33m, Longitud = -58m }, inexistente, fecha)));
    var e2 = await Capturar(() => f.CatalogoAsync(c => new ParadasService(new ParadasRepository(c)).ActualizarAsync(parada.Id!, new ParadaDto { Nombre = "Sin actor B " + f.Sufijo, Latitud = -33m, Longitud = -58m }, inexistente, fecha)));
    var e3 = await Capturar(() => f.CatalogoAsync(c => new TramosService(new TramosRepository(c)).CrearAsync(new TramoDto { OrigenId = otra.Id!, DestinoId = tercera.Id! }, inexistente, fecha)));
    var e4 = await Capturar(() => f.CatalogoAsync(c => new TramosService(new TramosRepository(c)).ActualizarAsync(tramo.Id!, new TramoDto { OrigenId = parada.Id!, DestinoId = otra.Id! }, inexistente, fecha)));
    Verificar(new[] { e1, e2, e3, e4 }.All(e => e is ActorAdministrativoInexistenteException), "(h) a missing actor on parada/tramo create and update throws ActorAdministrativoInexistenteException (mapped to 401)");
    Verificar(await f.AuditoriasTotalesAsync() == auditoriasAntes && await f.ContarAsync(c => c.Paradas.CountAsync()) == paradasAntes && await f.ContarAsync(c => c.Tramos.CountAsync()) == tramosAntes
        && await f.ExisteAsync(c => c.Paradas.AnyAsync(p => p.Id == parada.Id && p.Nombre == "Auditada A2 " + f.Sufijo))
        && await f.ExisteAsync(c => c.Tramos.AnyAsync(t => t.Id == tramo.Id && t.DestinoId == tercera.Id)),
        "(h) the missing-actor rejections wrote no audit row, created no parada/tramo and left the existing rows unchanged");
}

// (j) MVP-007-10: borrados de tramo, servicio y tarifa con el repositorio y el servicio reales: éxito (entidad borrada + una fila de auditoría) y
// rollback (actor inexistente: la entidad sigue y la cantidad de auditorías no cambia). Paradas y tramos propios (GUID aislado).
static async Task AuditoriaBorradosCatalogoAsync(Fixture f)
{
    var fecha = DateTime.UtcNow;
    var origen = await f.CatalogoAsync(c => new ParadasService(new ParadasRepository(c)).CrearAsync(new ParadaDto { Nombre = "Borrado A " + f.Sufijo, Latitud = -33m, Longitud = -58m }, f.AdminA.Publico, fecha));
    var destino = await f.CatalogoAsync(c => new ParadasService(new ParadasRepository(c)).CrearAsync(new ParadaDto { Nombre = "Borrado B " + f.Sufijo, Latitud = -34m, Longitud = -57m }, f.AdminA.Publico, fecha));
    var dtoServicio = new ServicioDto { Salida = fecha.AddDays(400), Llegada = fecha.AddDays(400).AddHours(1), Capacidad = 10, PoliticaAsiento = PoliticaAsiento.SinAsiento };
    var dtoTarifa = new TarifaDto { Importe = 100m, VigenteDesde = fecha.Date, VigenteHasta = fecha.Date.AddDays(30) };

    async Task<string> NuevoTramoAsync() => (await f.CatalogoAsync(c => new TramosService(new TramosRepository(c)).CrearAsync(new TramoDto { OrigenId = origen.Id!, DestinoId = destino.Id! }, f.AdminA.Publico, fecha))).Id!;
    async Task<string> NuevoServicioAsync(string tramoId) { dtoServicio.TramoId = tramoId; return (await f.CatalogoAsync(c => new ServiciosService(new ServiciosRepository(c)).CrearAsync(dtoServicio, f.AdminA.Publico, fecha))).Id!; }
    async Task<string> NuevaTarifaAsync(string tramoId) { dtoTarifa.TramoId = tramoId; return (await f.CatalogoAsync(c => new TarifasService(new TarifasRepository(c)).CrearAsync(dtoTarifa, f.AdminA.Publico, fecha))).Id!; }

    var tramoId = await NuevoTramoAsync();
    var servicioId = await NuevoServicioAsync(tramoId);
    var tarifaId = await NuevaTarifaAsync(tramoId);
    var inexistente = "actor-inexistente-" + Guid.NewGuid().ToString("N");

    // Rollback: con un actor inexistente no se borra nada ni se escribe auditoría.
    var totalAntes = await f.AuditoriasTotalesAsync();
    var errores = new[]
    {
        await Capturar(() => f.CatalogoAsync(async c => { await new ServiciosService(new ServiciosRepository(c)).EliminarAsync(servicioId, inexistente, fecha); return true; })),
        await Capturar(() => f.CatalogoAsync(async c => { await new TarifasService(new TarifasRepository(c)).EliminarAsync(tarifaId, inexistente, fecha); return true; })),
        await Capturar(() => f.CatalogoAsync(async c => { await new TramosService(new TramosRepository(c)).EliminarAsync(tramoId, inexistente, fecha); return true; }))
    };
    Verificar(errores.All(e => e is ActorAdministrativoInexistenteException), "(j) a missing actor on servicio/tarifa/tramo delete throws ActorAdministrativoInexistenteException (mapped to 401)");
    Verificar(await f.AuditoriasTotalesAsync() == totalAntes
        && await f.ExisteAsync(c => c.Servicios.AnyAsync(x => x.Id == servicioId)) && await f.ExisteAsync(c => c.Tarifas.AnyAsync(x => x.Id == tarifaId))
        && await f.ExisteAsync(c => c.Tramos.AnyAsync(x => x.Id == tramoId)),
        "(j) the missing-actor delete rejections left servicio, tarifa and tramo present and wrote no audit row");

    // Un tramo usado por un servicio sigue sin poder borrarse (DbUpdateException → 409) y no deja auditoría.
    var enUso = await Capturar(() => f.CatalogoAsync(async c => { await new TramosService(new TramosRepository(c)).EliminarAsync(tramoId, f.AdminA.Publico, fecha); return true; }));
    Verificar(enUso is DbUpdateException && await f.AuditoriasTotalesAsync() == totalAntes && await f.ExisteAsync(c => c.Tramos.AnyAsync(x => x.Id == tramoId)),
        "(j) deleting a tramo used by a servicio fails with DbUpdateException (409) and writes no audit row");

    // Éxito: una fila de auditoría por borrado, con actor, acción, recurso, objetivo y fecha UTC.
    async Task VerificarAuditoriaAsync(string recurso, string id, string nombre)
    {
        var filas = await f.AuditoriasCatalogoAsync(recurso, id);
        var borrado = filas.Where(a => a.Accion == "eliminar").ToList();
        Verificar(borrado.Count == 1 && borrado[0].ActorUsuarioId == f.AdminA.Id && borrado[0].Recurso == recurso && borrado[0].IdentificadorPublicoObjetivo == id
            && borrado[0].FechaUtc.Kind == DateTimeKind.Utc && Math.Abs((borrado[0].FechaUtc - fecha).TotalSeconds) < 1,
            $"(j) deleting a {nombre} writes exactly one audit row (accion eliminar, recurso, target = id, actor, UTC date)");
    }
    await f.CatalogoAsync(async c => { await new ServiciosService(new ServiciosRepository(c)).EliminarAsync(servicioId, f.AdminA.Publico, fecha); return true; });
    Verificar(!await f.ExisteAsync(c => c.Servicios.AnyAsync(x => x.Id == servicioId)), "(j) the deleted servicio is gone");
    await VerificarAuditoriaAsync("servicio", servicioId, "servicio");
    await f.CatalogoAsync(async c => { await new TarifasService(new TarifasRepository(c)).EliminarAsync(tarifaId, f.AdminA.Publico, fecha); return true; });
    Verificar(!await f.ExisteAsync(c => c.Tarifas.AnyAsync(x => x.Id == tarifaId)), "(j) the deleted tarifa is gone");
    await VerificarAuditoriaAsync("tarifa", tarifaId, "tarifa");
    await f.CatalogoAsync(async c => { await new TramosService(new TramosRepository(c)).EliminarAsync(tramoId, f.AdminA.Publico, fecha); return true; });
    Verificar(!await f.ExisteAsync(c => c.Tramos.AnyAsync(x => x.Id == tramoId)), "(j) the deleted tramo is gone");
    await VerificarAuditoriaAsync("tramo", tramoId, "tramo");
    Verificar(await f.AuditoriasTotalesAsync() == totalAntes + 3, "(j) the three deletes added exactly three audit rows");
}

// (k) MVP-007-10: feriados, excepciones y salidas con el servicio y el repositorio reales de CatalogoAdministracion (lectura real del catálogo):
// éxito (cambio persistido + una fila de auditoría), sin cambios (sin fila) y rollback (actor inexistente: datos y cantidad de auditorías intactos).
// Fechas aleatorias lejanas y un bloque/ruta propios (GUID aislado): no tocan el catálogo demo.
static async Task AuditoriaCalendarioYSalidasAsync(Fixture f)
{
    var fecha = DateTime.UtcNow;
    var admin = f.AdminA.Publico;
    var inexistente = "actor-inexistente-" + Guid.NewGuid().ToString("N");
    Task<T> Servicio<T>(Func<CatalogoAdministracionService, Task<T>> operacion) =>
        f.CatalogoAsync(c => operacion(new CatalogoAdministracionService(new CatalogoRepository(c), new CatalogoAdministracionRepository(c))));
    Task ServicioVoid(Func<CatalogoAdministracionService, Task> operacion) =>
        f.CatalogoAsync(async c => { await operacion(new CatalogoAdministracionService(new CatalogoRepository(c), new CatalogoAdministracionRepository(c))); return 0; });
    async Task<int> EventosAsync(string accion, string recurso, string objetivo) => (await f.AuditoriasCatalogoAsync(recurso, objetivo))
        .Count(a => a.Accion == accion && a.ActorUsuarioId == f.AdminA.Id && a.FechaUtc.Kind == DateTimeKind.Utc && Math.Abs((a.FechaUtc - fecha).TotalSeconds) < 1);
    async Task<bool> SinAuditoriaAsync(Func<Task> operacion, int total, Type esperado)
    {
        var error = await Capturar(operacion);
        return error?.GetType() == esperado && await f.AuditoriasTotalesAsync() == total;
    }

    // Feriado.
    var dia = new DateOnly(2500, 1, 1).AddDays(Random.Shared.Next(0, 100000));
    var objetivoFeriado = dia.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    var diaDb = dia.ToDateTime(TimeOnly.MinValue);
    var total = await f.AuditoriasTotalesAsync();
    Verificar(await SinAuditoriaAsync(() => Servicio(s => s.CrearFeriadoAsync(new FeriadoEscrituraDto { Fecha = dia, Nombre = "Feriado auditado" }, inexistente, fecha)), total, typeof(ActorAdministrativoInexistenteException))
        && !await f.ExisteAsync(c => c.Feriados.AnyAsync(x => x.Fecha == diaDb)), "(k) creating a feriado with a missing actor throws ActorAdministrativoInexistenteException, creates nothing and writes no audit row");
    await Servicio(s => s.CrearFeriadoAsync(new FeriadoEscrituraDto { Fecha = dia, Nombre = "Feriado auditado" }, admin, fecha));
    Verificar(await f.ExisteAsync(c => c.Feriados.AnyAsync(x => x.Fecha == diaDb && x.Nombre == "Feriado auditado")) && await EventosAsync("crear", "feriado", objetivoFeriado) == 1
        && await f.AuditoriasTotalesAsync() == total + 1, "(k) creating a feriado persists it and writes exactly one audit row (crear, feriado, yyyy-MM-dd, actor, UTC date)");
    await Servicio(s => s.ActualizarFeriadoAsync(dia, new FeriadoEscrituraDto { Nombre = "Feriado auditado" }, admin, fecha));
    Verificar(await f.AuditoriasTotalesAsync() == total + 1, "(k) updating a feriado with the stored values writes no audit row");
    Verificar(await SinAuditoriaAsync(() => Servicio(s => s.ActualizarFeriadoAsync(dia, new FeriadoEscrituraDto { Nombre = "Cambiado" }, inexistente, fecha)), total + 1, typeof(ActorAdministrativoInexistenteException))
        && await f.ExisteAsync(c => c.Feriados.AnyAsync(x => x.Fecha == diaDb && x.Nombre == "Feriado auditado")), "(k) updating a feriado with a missing actor leaves its name and the audit count unchanged");
    await Servicio(s => s.ActualizarFeriadoAsync(dia, new FeriadoEscrituraDto { Nombre = "Feriado cambiado" }, admin, fecha));
    Verificar(await f.ExisteAsync(c => c.Feriados.AnyAsync(x => x.Fecha == diaDb && x.Nombre == "Feriado cambiado")) && await EventosAsync("actualizar", "feriado", objetivoFeriado) == 1
        && await f.AuditoriasTotalesAsync() == total + 2, "(k) updating a feriado persists the change and writes exactly one actualizar audit row");
    Verificar(await SinAuditoriaAsync(() => ServicioVoid(s => s.EliminarFeriadoAsync(dia, inexistente, fecha)), total + 2, typeof(ActorAdministrativoInexistenteException))
        && await f.ExisteAsync(c => c.Feriados.AnyAsync(x => x.Fecha == diaDb)), "(k) deleting a feriado with a missing actor keeps it and writes no audit row (ExecuteDelete rolled back)");
    await ServicioVoid(s => s.EliminarFeriadoAsync(dia, admin, fecha));
    Verificar(!await f.ExisteAsync(c => c.Feriados.AnyAsync(x => x.Fecha == diaDb)) && await EventosAsync("eliminar", "feriado", objetivoFeriado) == 1
        && await f.AuditoriasTotalesAsync() == total + 3, "(k) deleting a feriado removes it and writes exactly one eliminar audit row");

    // Excepción de calendario (global: sin bloque).
    ExcepcionEscrituraDto DtoExcepcion(string motivo) => new() { Desde = dia, Hasta = dia, Tipo = TipoExcepcion.SinServicio, Motivo = motivo };
    total = await f.AuditoriasTotalesAsync();
    Verificar(await SinAuditoriaAsync(() => Servicio(s => s.CrearExcepcionAsync(DtoExcepcion("Paro auditado"), inexistente, fecha)), total, typeof(ActorAdministrativoInexistenteException))
        && !await f.ExisteAsync(c => c.ExcepcionesCalendario.AnyAsync(x => x.Desde == diaDb)), "(k) creating an excepcion with a missing actor creates nothing and writes no audit row");
    var excepcion = await Servicio(s => s.CrearExcepcionAsync(DtoExcepcion("Paro auditado"), admin, fecha));
    Verificar(await f.ExisteAsync(c => c.ExcepcionesCalendario.AnyAsync(x => x.Id == excepcion.Id && x.Motivo == "Paro auditado")) && await EventosAsync("crear", "excepcion", excepcion.Id) == 1
        && await f.AuditoriasTotalesAsync() == total + 1, "(k) creating an excepcion persists it and writes exactly one audit row (crear, excepcion, id, actor, UTC date)");
    await Servicio(s => s.ActualizarExcepcionAsync(excepcion.Id, DtoExcepcion("Paro auditado"), admin, fecha));
    Verificar(await f.AuditoriasTotalesAsync() == total + 1, "(k) updating an excepcion with the stored values writes no audit row");
    Verificar(await SinAuditoriaAsync(() => Servicio(s => s.ActualizarExcepcionAsync(excepcion.Id, DtoExcepcion("Cambiado"), inexistente, fecha)), total + 1, typeof(ActorAdministrativoInexistenteException))
        && await f.ExisteAsync(c => c.ExcepcionesCalendario.AnyAsync(x => x.Id == excepcion.Id && x.Motivo == "Paro auditado")), "(k) updating an excepcion with a missing actor leaves it and the audit count unchanged");
    await Servicio(s => s.ActualizarExcepcionAsync(excepcion.Id, DtoExcepcion("Paro cambiado"), admin, fecha));
    Verificar(await f.ExisteAsync(c => c.ExcepcionesCalendario.AnyAsync(x => x.Id == excepcion.Id && x.Motivo == "Paro cambiado")) && await EventosAsync("actualizar", "excepcion", excepcion.Id) == 1
        && await f.AuditoriasTotalesAsync() == total + 2, "(k) updating an excepcion persists the change and writes exactly one actualizar audit row");
    Verificar(await SinAuditoriaAsync(() => ServicioVoid(s => s.EliminarExcepcionAsync(excepcion.Id, inexistente, fecha)), total + 2, typeof(ActorAdministrativoInexistenteException))
        && await f.ExisteAsync(c => c.ExcepcionesCalendario.AnyAsync(x => x.Id == excepcion.Id)), "(k) deleting an excepcion with a missing actor keeps it and writes no audit row (ExecuteDelete rolled back)");
    await ServicioVoid(s => s.EliminarExcepcionAsync(excepcion.Id, admin, fecha));
    Verificar(!await f.ExisteAsync(c => c.ExcepcionesCalendario.AnyAsync(x => x.Id == excepcion.Id)) && await EventosAsync("eliminar", "excepcion", excepcion.Id) == 1
        && await f.AuditoriasTotalesAsync() == total + 3, "(k) deleting an excepcion removes it and writes exactly one eliminar audit row");

    // Salida: ruta propia con tres paradas.
    var paradas = new List<Parada>();
    for (var i = 0; i < 3; i++)
    {
        var nueva = await f.CatalogoAsync(c => new ParadasService(new ParadasRepository(c)).CrearAsync(new ParadaDto { Nombre = $"Salida auditada {i} {f.Sufijo}", Latitud = -33m - i, Longitud = -58m }, admin, fecha));
        paradas.Add(new Parada { Id = nueva.Id!, Nombre = nueva.Nombre, Latitud = nueva.Latitud, Longitud = nueva.Longitud });
    }
    var bloque = new BloqueHorario { Clave = "K-" + f.Sufijo, Nombre = "Bloque auditado " + f.Sufijo, Empresa = "Prueba", FuenteUrl = "https://example.test" };
    var ruta = new RutaCatalogo { BloqueId = bloque.Id, Clave = "KR-" + f.Sufijo, Familia = "Prueba", Nombre = "Ruta auditada " + f.Sufijo, VehiculoId = Vehiculo.Academicos[0].Id };
    await f.CatalogoAsync(async c =>
    {
        c.BloquesHorario.Add(bloque); c.Rutas.Add(ruta);
        c.ParadasRuta.AddRange(paradas.Select((p, i) => new ParadaRuta { RutaId = ruta.Id, Orden = i + 1, ParadaId = p.Id }));
        await c.SaveChangesAsync();
        return 0;
    });
    SalidaEscrituraDto DtoSalida(string? nota, int minuto = 0) => new()
    {
        RutaId = ruta.Id, Dias = DiasOperacion.LunesAViernes, Nota = nota,
        Horas = [new() { Orden = 1, Hora = new TimeOnly(8, minuto) }, new() { Orden = 2, Hora = new TimeOnly(8, 20 + minuto) }, new() { Orden = 3, Hora = new TimeOnly(8, 45 + minuto) }]
    };
    total = await f.AuditoriasTotalesAsync();
    Verificar(await SinAuditoriaAsync(() => Servicio(s => s.CrearSalidaAsync(DtoSalida("Auditada"), inexistente, fecha)), total, typeof(ActorAdministrativoInexistenteException))
        && await f.ContarAsync(c => c.SalidasCatalogo.CountAsync(x => x.RutaId == ruta.Id)) == 0, "(k) creating a salida with a missing actor creates no salida or horas and writes no audit row");
    var salida = await Servicio(s => s.CrearSalidaAsync(DtoSalida("Auditada"), admin, fecha));
    Verificar(salida.Id.Length <= 43 && await f.ExisteAsync(c => c.SalidasCatalogo.AnyAsync(x => x.Id == salida.Id && x.Activo && x.Nota == "Auditada"))
        && await f.ContarAsync(c => c.HorasSalida.CountAsync(h => h.SalidaId == salida.Id)) == 3 && await EventosAsync("crear", "salida", salida.Id) == 1
        && await f.AuditoriasTotalesAsync() == total + 1, "(k) creating a salida persists it with its horas and writes exactly one audit row (crear, salida, id, actor, UTC date)");
    await Servicio(s => s.ActualizarSalidaAsync(salida.Id, DtoSalida("Auditada"), admin, fecha));
    Verificar(await f.AuditoriasTotalesAsync() == total + 1, "(k) updating a salida with the stored values writes no audit row");
    Verificar(await SinAuditoriaAsync(() => Servicio(s => s.ActualizarSalidaAsync(salida.Id, DtoSalida("Cambiada", 5), inexistente, fecha)), total + 1, typeof(ActorAdministrativoInexistenteException))
        && await f.ExisteAsync(c => c.SalidasCatalogo.AnyAsync(x => x.Id == salida.Id && x.Nota == "Auditada"))
        && await f.ContarAsync(c => c.HorasSalida.CountAsync(h => h.SalidaId == salida.Id && h.Hora == new TimeSpan(8, 0, 0))) == 1,
        "(k) updating a salida with a missing actor leaves its nota, horas and the audit count unchanged");
    await Servicio(s => s.ActualizarSalidaAsync(salida.Id, DtoSalida("Cambiada", 5), admin, fecha));
    Verificar(await f.ExisteAsync(c => c.SalidasCatalogo.AnyAsync(x => x.Id == salida.Id && x.Nota == "Cambiada"))
        && await f.ContarAsync(c => c.HorasSalida.CountAsync(h => h.SalidaId == salida.Id && h.Hora == new TimeSpan(8, 5, 0))) == 1
        && await EventosAsync("actualizar", "salida", salida.Id) == 1 && await f.AuditoriasTotalesAsync() == total + 2,
        "(k) updating a salida persists the change and writes exactly one actualizar audit row");
    Verificar(await SinAuditoriaAsync(() => ServicioVoid(s => s.EliminarSalidaAsync(salida.Id, inexistente, fecha)), total + 2, typeof(ActorAdministrativoInexistenteException))
        && await f.ExisteAsync(c => c.SalidasCatalogo.AnyAsync(x => x.Id == salida.Id && x.Activo)), "(k) deleting a salida with a missing actor keeps it active and writes no audit row");
    await ServicioVoid(s => s.EliminarSalidaAsync(salida.Id, admin, fecha));
    Verificar(await f.ExisteAsync(c => c.SalidasCatalogo.AnyAsync(x => x.Id == salida.Id && !x.Activo)) && await EventosAsync("eliminar", "salida", salida.Id) == 1
        && await f.AuditoriasTotalesAsync() == total + 3, "(k) deleting a salida deactivates it and writes exactly one eliminar audit row");
    Verificar(await SinAuditoriaAsync(() => ServicioVoid(s => s.EliminarSalidaAsync(salida.Id, admin, fecha)), total + 3, typeof(KeyNotFoundException)),
        "(k) deleting an already inactive salida throws KeyNotFoundException (404) and writes no audit row");
}

// (i) Generación real: el servicio y el repositorio reales contra MySQL. El catálogo es propio y aislado (GUID): las paradas, el bloque, la ruta y la
// salida del catálogo se insertan con identificadores nuevos (las claves foráneas lo exigen) y la fecha cae en 2099, donde el catálogo demo no genera nada.
// Solo el ICatalogoRepository es un doble: devuelve ese catálogo aislado en memoria (más un feriado 2099) sin leer el catálogo compartido.
static async Task AuditoriaGeneracionAsync(Fixture f)
{
    var fecha = DateTime.UtcNow;
    var paradas = new List<Parada>();
    for (var i = 0; i < 3; i++)
    {
        var nueva = await f.CatalogoAsync(c => new ParadasService(new ParadasRepository(c)).CrearAsync(new ParadaDto { Nombre = $"Generada {i} {f.Sufijo}", Latitud = -33m - i, Longitud = -58m }, f.AdminA.Publico, fecha));
        paradas.Add(new Parada { Id = nueva.Id!, Nombre = nueva.Nombre, Latitud = nueva.Latitud, Longitud = nueva.Longitud });
    }
    var vehiculo = Vehiculo.Academicos[0];
    var bloque = new BloqueHorario { Clave = "B-" + f.Sufijo, Nombre = "Bloque de prueba " + f.Sufijo, Empresa = "Prueba", FuenteUrl = "https://example.test" };
    var ruta = new RutaCatalogo { BloqueId = bloque.Id, Clave = "R-" + f.Sufijo, Familia = "Prueba", Nombre = "Ruta de prueba " + f.Sufijo, VehiculoId = vehiculo.Id };
    var paradasRuta = paradas.Select((p, i) => new ParadaRuta { RutaId = ruta.Id, Orden = i + 1, ParadaId = p.Id }).ToList();
    var salidaCatalogo = new SalidaCatalogo { RutaId = ruta.Id, Dias = DiasOperacion.LunesAViernes };
    var horas = new[] { new TimeSpan(8, 0, 0), new TimeSpan(8, 20, 0), new TimeSpan(8, 45, 0) }
        .Select((h, i) => new HoraSalida { SalidaId = salidaCatalogo.Id, Orden = i + 1, Hora = h }).ToList();
    await f.CatalogoAsync(async c =>
    {
        c.BloquesHorario.Add(bloque); c.Rutas.Add(ruta); c.ParadasRuta.AddRange(paradasRuta); c.SalidasCatalogo.Add(salidaCatalogo); c.HorasSalida.AddRange(horas);
        await c.SaveChangesAsync();
        // El contador SA- puede no existir en una base de pruebas sin escenario: se crea alineado con las salidas que ya haya.
        await c.Database.ExecuteSqlRawAsync("INSERT IGNORE INTO contador_entidad (prefijo, ultimo) SELECT 'SA-', COALESCE(MAX(CAST(SUBSTRING(salida_id, 4) AS UNSIGNED)), 0) FROM salida");
        return 0;
    });
    var datos = new DatosCatalogo([bloque], [ruta], paradasRuta, [salidaCatalogo], horas, paradas, [new Feriado { Fecha = new DateTime(2099, 1, 1), Nombre = "Prueba" }], []);
    var lunes = new DateOnly(2099, 3, 2);
    while (lunes.DayOfWeek != DayOfWeek.Monday) lunes = lunes.AddDays(1);
    var martes = lunes.AddDays(1);
    Task<ResultadoGeneracionDto> Generar(DateOnly dia, string? actor) => f.CatalogoAsync(c =>
        new GeneracionServiciosService(new CatalogoFijo(datos), new GeneracionServiciosRepository(c))
            .GenerarAsync(new GenerarServiciosDto { Desde = dia, Hasta = dia }, actor, fecha));
    Task<int> Contador() => f.ContarAsync(async c => (int)(await c.Contadores.AsNoTracking().SingleAsync(x => x.Prefijo == "SA-")).Ultimo);
    Task<int> Contar<T>(Func<BerrutiDbContext, IQueryable<T>> consulta) => f.ContarAsync(c => consulta(c).CountAsync());

    var paradaIds = paradas.Select(p => p.Id).ToList();
    var contador0 = await Contador();
    var auditorias0 = await f.AuditoriasTotalesAsync();
    var resultado = await Generar(lunes, f.AdminA.Publico);
    var tramos = await f.CatalogoAsync(c => c.Tramos.AsNoTracking().Where(t => paradaIds.Contains(t.OrigenId) && paradaIds.Contains(t.DestinoId)).ToListAsync());
    var servicios = await f.CatalogoAsync(c => c.Servicios.AsNoTracking().Where(s => s.SalidaCatalogoId == salidaCatalogo.Id).ToListAsync());
    Verificar(resultado.TramosCreados == 3 && resultado.ServiciosCreados == 3 && resultado.SalidasCreadas == 1 && tramos.Count == 3 && servicios.Count == 3
        && await Contar(c => c.Salidas.Where(s => s.SalidaCatalogoId == salidaCatalogo.Id)) == 1 && await Contador() == contador0 + 1,
        "(i) real generation persists the new tramos, servicios and salida and advances the SA- counter by one");
    var audit = await f.CatalogoAsync(c => c.AuditoriasAdministrativas.AsNoTracking()
        .Where(a => a.Accion == "crear" && (a.Recurso == "tramo" || a.Recurso == "servicio")).ToListAsync());
    var propias = audit.Where(a => tramos.Any(t => t.Id == a.IdentificadorPublicoObjetivo) || servicios.Any(s => s.Id == a.IdentificadorPublicoObjetivo)).ToList();
    Verificar(propias.Count == 6 && await f.AuditoriasTotalesAsync() == auditorias0 + 6
        && tramos.All(t => propias.Count(a => a.Recurso == "tramo" && a.IdentificadorPublicoObjetivo == t.Id && a.DetalleSeguro == "Tramo generado") == 1)
        && servicios.All(s => propias.Count(a => a.Recurso == "servicio" && a.IdentificadorPublicoObjetivo == s.Id && a.DetalleSeguro == "Servicio generado") == 1)
        && propias.All(a => a.ActorUsuarioId == f.AdminA.Id && a.FechaUtc.Kind == DateTimeKind.Utc),
        "(i) exactly one audit row per new tramo and per new servicio, with the correct actor, accion crear and safe public target");

    var repetido = await Generar(lunes, f.AdminA.Publico);
    Verificar(repetido.ServiciosCreados == 0 && repetido.TramosCreados == 0 && repetido.SalidasCreadas == 0
        && await f.AuditoriasTotalesAsync() == auditorias0 + 6 && await Contador() == contador0 + 1,
        "(i) repeating the same generation creates nothing, writes no new audit row and leaves the SA- counter unchanged");

    var serviciosAntes = await Contar(c => c.Servicios.Where(s => s.SalidaCatalogoId == salidaCatalogo.Id));
    var salidasAntes = await Contar(c => c.Salidas.Where(s => s.SalidaCatalogoId == salidaCatalogo.Id));
    var tramosAntes = await Contar(c => c.Tramos.Where(t => paradaIds.Contains(t.OrigenId)));
    var auditoriasAntes = await f.AuditoriasTotalesAsync();
    var contadorAntes = await Contador();
    var error = await Capturar(() => Generar(martes, "actor-inexistente-" + Guid.NewGuid().ToString("N")));
    Verificar(error is ActorAdministrativoInexistenteException
        && await Contar(c => c.Servicios.Where(s => s.SalidaCatalogoId == salidaCatalogo.Id)) == serviciosAntes
        && await Contar(c => c.Salidas.Where(s => s.SalidaCatalogoId == salidaCatalogo.Id)) == salidasAntes
        && await Contar(c => c.Tramos.Where(t => paradaIds.Contains(t.OrigenId))) == tramosAntes
        && await f.AuditoriasTotalesAsync() == auditoriasAntes && await Contador() == contadorAntes,
        "(i) a missing actor throws ActorAdministrativoInexistenteException and rolls back: no salida, servicio, tramo or audit row and the SA- counter unchanged");

    var sinAuditoria = await Generar(martes, null);
    Verificar(sinAuditoria.ServiciosCreados == 3 && sinAuditoria.SalidasCreadas == 1 && await f.AuditoriasTotalesAsync() == auditoriasAntes
        && await Contar(c => c.Servicios.Where(s => s.SalidaCatalogoId == salidaCatalogo.Id)) == serviciosAntes + 3,
        "(i) a null actor (local reset) generates the next day without writing audit rows");
}


// Determinista: el cambio de rol ya leyó la cuenta y espera la fila mientras otra transacción suma su incremento.
static async Task IncrementoDuranteLaEsperaAsync(Fixture f)
{
    var objetivo = await f.NuevoUsuarioAsync(nameof(RolIngreso.Pasajero));
    await using var contexto = f.CrearContexto();
    await using var bloqueo = await contexto.Database.BeginTransactionAsync();
    await contexto.Database.ExecuteSqlInterpolatedAsync($"UPDATE usuario SET version_credencial = version_credencial + 1 WHERE usuario_id = {objetivo.Id}");
    var cambio = f.AsignarAsync(objetivo.Publico, nameof(RolIngreso.Cobrador), f.AdminA.Publico);
    await Task.Delay(1000);
    var esperaba = !cambio.IsCompleted;
    await bloqueo.CommitAsync();
    await cambio;
    var version = (await f.EstadoAsync(objetivo)).Version;
    Verificar(esperaba && version == 2, $"(l2) a role change that waited for another increment keeps both (version {version})");
}

// Restablecer la contraseña y cambiar el rol a la vez: los dos incrementos de versión quedan.
static async Task RestablecimientoYCambioDeRolAsync(Fixture f)
{
    for (var i = 0; i < Fixture.Repeticiones; i++)
    {
        var objetivo = await f.NuevoUsuarioAsync(nameof(RolIngreso.Pasajero));
        var hash = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var ahora = DateTime.UtcNow;
        await using (var contexto = f.CrearContexto())
            await new RecuperacionRepository(contexto, new PasswordHasher<Usuario>()).GuardarAsync(objetivo.Id, hash, ahora, TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(1));
        using var barrera = new Barrier(2);
        var restablecer = Task.Run(async () =>
        {
            await using var contexto = f.CrearContexto();
            barrera.SignalAndWait();
            return await new RecuperacionRepository(contexto, new PasswordHasher<Usuario>()).RestablecerAsync(hash, "clave-nueva-de-prueba", ahora.AddSeconds(1));
        });
        var cambiar = Task.Run(async () =>
        {
            barrera.SignalAndWait();
            return await f.AsignarAsync(objetivo.Publico, nameof(RolIngreso.Cobrador), f.AdminA.Publico);
        });
        await Task.WhenAll(restablecer, cambiar);
        var estado = await f.EstadoAsync(objetivo);
        Verificar(restablecer.Result && cambiar.Result.CambioRealizado && estado.Version == 2,
            $"(l#{i + 1}) a password reset and a role change at once both increment the credential version (version {estado.Version})");
    }
}

// El ingreso lee la versión antes que el rol. Un cambio de rol en el medio, o justo después, nunca produce un token que
// combine el rol anterior con la versión nueva: ese token queda rechazado por versión.
static async Task IngresoDuranteCambioDeRolAsync(Fixture f)
{
    foreach (var antesDeLeerElRol in new[] { true, false })
    {
        var objetivo = await f.NuevoUsuarioAsync(nameof(RolIngreso.Pasajero));
        await using var contexto = f.CrearContexto();
        var cuentas = new CuentasConCambio(
            new CuentasRepository(contexto, new ContadoresRepository(contexto, new Correlativo()), new PasswordHasher<Usuario>()),
            () => f.AsignarAsync(objetivo.Publico, nameof(RolIngreso.Cobrador), f.AdminA.Publico), antesDeLeerElRol);
        var emisor = new EmisorJwt(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "clave-sintetica-solo-pruebas-0123456789-abcdef", ["Jwt:Issuer"] = "pruebas", ["Jwt:Audience"] = "pruebas"
        }).Build());
        var servicio = new AutenticacionService(cuentas, new PasswordHasher<Usuario>(), emisor, TimeProvider.System);
        var correo = await contexto.Usuarios.AsNoTracking().Where(u => u.Identificador == objetivo.Id).Select(u => u.Correo).SingleAsync();
        var respuesta = await servicio.IngresarAsync(new SolicitudIngresoDto { Correo = correo, Contrasena = f.Password });
        var carga = respuesta!.Token.Split('.')[1].Replace('-', '+').Replace('_', '/');
        var claims = System.Text.Json.JsonDocument.Parse(Convert.FromBase64String(carga.PadRight((carga.Length + 3) / 4 * 4, '='))).RootElement;
        var versionToken = claims.TryGetProperty(EmisorJwt.ClaimVersion, out var v) ? int.Parse(v.ToString()) : 0;
        var vigente = (await f.EstadoAsync(objetivo)).Version;
        Verificar(vigente == 1 && versionToken == 0,
            $"(m) a login racing a role change ({(antesDeLeerElRol ? "before" : "after")} the role is read) issues a token that the new version rejects (token {versionToken}, current {vigente})");
    }
}

// El guardado con auditoría no abre ni confirma nada si el llamador ya tiene una transacción.
static async Task AuditoriaEnTransaccionAbiertaAsync(Fixture f)
{
    var antes = await f.AuditoriasTotalesAsync();
    var id = Guid.NewGuid().ToString();
    await using (var contexto = f.CrearContexto())
    {
        await using var transaccion = await contexto.Database.BeginTransactionAsync();
        contexto.Paradas.Add(new Parada { Id = id, Nombre = "Ambiente " + f.Sufijo, Latitud = -33m, Longitud = -58m });
        await contexto.GuardarConAuditoriaAsync(f.AdminA.Publico, DateTime.UtcNow, "crear", "parada", id, "Prueba");
        await transaccion.RollbackAsync();
    }
    Verificar(await f.AuditoriasTotalesAsync() == antes && !await f.ExisteAsync(c => c.Paradas.AnyAsync(p => p.Id == id)),
        "(n) inside a caller's transaction the audited save joins it and rolls back with it");
}

// Arranca las dos operaciones a la vez (cada una con su propio DbContext/repositorio) y captura el resultado o la excepción.
static async Task<(AsignacionRolRegistro? Resultado, Exception? Error)[]> ConcurrentesAsync(Fixture f, params Func<Task<AsignacionRolRegistro>>[] operaciones)
{
    using var barrera = new Barrier(operaciones.Length);
    var tareas = operaciones.Select(op => Task.Run(async () =>
    {
        barrera.SignalAndWait();
        try { return ((AsignacionRolRegistro?)await op(), (Exception?)null); }
        catch (Exception e) { return ((AsignacionRolRegistro?)null, (Exception?)e); }
    })).ToArray();
    return await Task.WhenAll(tareas);
}

static bool EsFalloEsperado(Exception? e) => e is UltimoAdministradorException or AsignacionRolConcurrenteException;

// (f) Dos cambios simultáneos sobre el mismo usuario: una única membresía, auditoría coherente y ningún fallo inesperado (500).
static async Task CambiosConcurrentesMismoUsuarioAsync(Fixture f)
{
    for (var i = 0; i < Fixture.Repeticiones; i++)
    {
        var objetivo = await f.NuevoUsuarioAsync(nameof(RolIngreso.Pasajero));
        var r = await ConcurrentesAsync(f,
            () => f.AsignarAsync(objetivo.Publico, nameof(RolIngreso.Cobrador), f.AdminA.Publico),
            () => f.AsignarAsync(objetivo.Publico, nameof(RolIngreso.Administrador), f.AdminB.Publico));
        Verificar(r.All(x => x.Error is null || EsFalloEsperado(x.Error)), $"(f#{i + 1}) every concurrent outcome is a result or AsignacionRolConcurrenteException (no 500-type error)");
        var exitos = r.Count(x => x.Resultado?.CambioRealizado == true);
        Verificar(exitos >= 1, $"(f#{i + 1}) at least one concurrent change succeeded");
        var estado = await f.EstadoAsync(objetivo);
        Verificar(estado.Membresias == 1, $"(f#{i + 1}) exactly one usuario_rol row remains (no duplicate membership)");
        Verificar(estado.Auditorias == exitos, $"(f#{i + 1}) audit rows equal the successful changes ({exitos}); a failed change leaves none");
        var detalles = await f.DetallesAuditoriaAsync(objetivo);
        Verificar(detalles.Contains(estado.Rol!) && detalles.All(d => d is nameof(RolIngreso.Cobrador) or nameof(RolIngreso.Administrador)),
            $"(f#{i + 1}) the final role matches an audited change");
        // Se devuelve a Pasajero para que un Administrador residual no altere los casos posteriores.
        if (estado.Rol == nameof(RolIngreso.Administrador)) await f.CambiarRolCrudoAsync(objetivo.Id, await f.RolIdAsync(nameof(RolIngreso.Pasajero)));
    }
}

// (g) Dos degradaciones simultáneas de los dos únicos administradores: al menos uno queda y el perdedor no deja auditoría.
// Como en (c), los demás administradores se mueven temporalmente a Pasajero y se restauran siempre en `finally`.
static async Task DegradacionesConcurrentesUltimosAdministradoresAsync(Fixture f)
{
    var rolAdmin = await f.RolIdAsync(nameof(RolIngreso.Administrador));
    var rolPasajero = await f.RolIdAsync(nameof(RolIngreso.Pasajero));
    var x = await f.NuevoUsuarioAsync(nameof(RolIngreso.Administrador));
    var y = await f.NuevoUsuarioAsync(nameof(RolIngreso.Administrador));
    List<string> otros;
    await using (var contexto = f.CrearContexto())
        otros = await contexto.UsuariosRoles.AsNoTracking().Where(m => m.RolId == rolAdmin && m.UsuarioId != x.Id && m.UsuarioId != y.Id).Select(m => m.UsuarioId).ToListAsync();
    try
    {
        foreach (var id in otros) await f.CambiarRolCrudoAsync(id, rolPasajero);
        for (var i = 0; i < Fixture.Repeticiones; i++)
        {
            await f.CambiarRolCrudoAsync(x.Id, rolAdmin);
            await f.CambiarRolCrudoAsync(y.Id, rolAdmin);
            await using (var contexto = f.CrearContexto())
                Verificar(await contexto.UsuariosRoles.CountAsync(m => m.RolId == rolAdmin) == 2, $"(g#{i + 1}) precondition: exactly two Administrador users exist");
            var antesX = await f.EstadoAsync(x);
            var antesY = await f.EstadoAsync(y);
            var r = await ConcurrentesAsync(f,
                () => f.AsignarAsync(x.Publico, nameof(RolIngreso.Pasajero), f.AdminA.Publico),
                () => f.AsignarAsync(y.Publico, nameof(RolIngreso.Pasajero), f.AdminA.Publico));
            var fallos = r.Where(e => e.Error is not null).Select(e => e.Error).ToList();
            Verificar(fallos.All(EsFalloEsperado), $"(g#{i + 1}) any failure is UltimoAdministradorException or AsignacionRolConcurrenteException");
            Verificar(r.Count(e => e.Resultado?.CambioRealizado == true) == 1 && fallos.Count == 1, $"(g#{i + 1}) exactly one demotion succeeds and the other is rejected");
            await using (var contexto = f.CrearContexto())
                Verificar(await contexto.UsuariosRoles.CountAsync(m => m.RolId == rolAdmin) >= 1, $"(g#{i + 1}) at least one Administrador remains");
            var despuesX = await f.EstadoAsync(x);
            var despuesY = await f.EstadoAsync(y);
            var (antesRechazado, despuesRechazado) = r[0].Error is not null ? (antesX, despuesX) : (antesY, despuesY);
            Verificar(despuesRechazado == antesRechazado && despuesRechazado.Rol == nameof(RolIngreso.Administrador),
                $"(g#{i + 1}) the rejected request left no audit row and its Administrador membership unchanged");
            Verificar(despuesX.Auditorias + despuesY.Auditorias - antesX.Auditorias - antesY.Auditorias == 1,
                $"(g#{i + 1}) exactly one new audit row exists for the two targets (the winner's)");
        }
    }
    finally
    {
        await f.CambiarRolCrudoAsync(x.Id, rolAdmin);
        await f.CambiarRolCrudoAsync(y.Id, rolAdmin);
        foreach (var id in otros) await f.CambiarRolCrudoAsync(id, rolAdmin);
    }
}

// (a) Repetir el rol vigente no escribe auditoría ni toca usuario_rol.
static async Task IdempotenciaAsync(Fixture f)
{
    var objetivo = await f.NuevoUsuarioAsync(nameof(RolIngreso.Pasajero));
    var antes = await f.EstadoAsync(objetivo);
    var r = await f.AsignarAsync(objetivo.Publico, nameof(RolIngreso.Pasajero), f.AdminA.Publico);
    var despues = await f.EstadoAsync(objetivo);
    Verificar(!r.CambioRealizado && r.Rol == nameof(RolIngreso.Pasajero), "same role reports CambioRealizado=false");
    Verificar(despues.Auditorias == 0 && despues == antes, "same role writes no auditoria_administrativa row and leaves usuario_rol unchanged");
}

// (b) Un cambio real persiste el rol y exactamente una auditoría con el actor correcto, en la misma transacción.
static async Task CambioAuditadoAsync(Fixture f)
{
    var objetivo = await f.NuevoUsuarioAsync(nameof(RolIngreso.Pasajero));
    var r = await f.AsignarAsync(objetivo.Publico, nameof(RolIngreso.Cobrador), f.AdminA.Publico);
    Verificar(r.CambioRealizado && r.Rol == nameof(RolIngreso.Cobrador), "a real change reports CambioRealizado=true");
    var estado = await f.EstadoAsync(objetivo);
    Verificar(estado.Membresias == 1 && estado.Rol == nameof(RolIngreso.Cobrador), "the new usuario_rol is persisted (single membership, new role)");
    Verificar(estado.Auditorias == 1, "exactly one audit row is written for the change");
    Verificar(estado.Version == 1, "a real role change increments the credential version once (the account has to sign in again)");
    await using var contexto = Crear(f.Conexion);
    var fila = await contexto.AuditoriasAdministrativas.AsNoTracking().SingleAsync(a => a.IdentificadorPublicoObjetivo == objetivo.Publico);
    Verificar(fila.ActorUsuarioId == f.AdminA.Id && fila.Accion == "asignar_rol" && fila.Recurso == "usuario"
        && fila.DetalleSeguro == nameof(RolIngreso.Cobrador) && fila.FechaUtc.Kind == DateTimeKind.Utc,
        "the audit row records the correct actor, action, resource, target and role");
}

// (c) y (c2): regla del último administrador.
// La base de prueba es compartida y puede tener otros Administrador. Para que (c) sea determinista, durante el caso se mueven
// temporalmente a Pasajero todos los administradores salvo el objetivo, y se restauran siempre en `finally`. Es aceptable
// porque la base es dedicada y descartable (AGENTS.md); ningún otro harness corre a la vez contra ella.
static async Task AdministradorAsync(Fixture f)
{
    // (c2) Con otro administrador vigente (AdminA y AdminB siempre existen), degradar a un administrador es válido.
    var tercero = await f.NuevoUsuarioAsync(nameof(RolIngreso.Administrador));
    var permitido = await f.AsignarAsync(tercero.Publico, nameof(RolIngreso.Pasajero), f.AdminA.Publico);
    Verificar(permitido.CambioRealizado && (await f.EstadoAsync(tercero)).Rol == nameof(RolIngreso.Pasajero),
        "demoting an Administrador is allowed while another Administrador exists");

    var ultimo = f.AdminB;
    var rolAdmin = await f.RolIdAsync(nameof(RolIngreso.Administrador));
    var rolPasajero = await f.RolIdAsync(nameof(RolIngreso.Pasajero));
    List<string> otros;
    await using (var contexto = Crear(f.Conexion))
        otros = await contexto.UsuariosRoles.AsNoTracking().Where(m => m.RolId == rolAdmin && m.UsuarioId != ultimo.Id).Select(m => m.UsuarioId).ToListAsync();
    try
    {
        foreach (var id in otros) await f.CambiarRolCrudoAsync(id, rolPasajero);
        await using (var contexto = Crear(f.Conexion))
            Verificar(await contexto.UsuariosRoles.CountAsync(m => m.RolId == rolAdmin) == 1, "precondition: the target is the only Administrador in the database");
        var antes = await f.EstadoAsync(ultimo);
        var totalAntes = await f.AuditoriasTotalesAsync();
        var error = await Capturar(() => f.AsignarAsync(ultimo.Publico, nameof(RolIngreso.Pasajero), f.AdminA.Publico));
        Verificar(error is UltimoAdministradorException, "removing the last Administrador is rejected (UltimoAdministradorException, mapped to 409)");
        Verificar(await f.EstadoAsync(ultimo) == antes && antes.Rol == nameof(RolIngreso.Administrador) && await f.AuditoriasTotalesAsync() == totalAntes,
            "the rejection leaves usuario_rol and auditoria_administrativa unchanged");
    }
    finally
    {
        foreach (var id in otros) await f.CambiarRolCrudoAsync(id, rolAdmin);
    }
}

// (d) Un actor inexistente se rechaza sin cambiar datos.
static async Task ActorInexistenteAsync(Fixture f)
{
    var objetivo = await f.NuevoUsuarioAsync(nameof(RolIngreso.Pasajero));
    var antes = await f.EstadoAsync(objetivo);
    var totalAntes = await f.AuditoriasTotalesAsync();
    var error = await Capturar(() => f.AsignarAsync(objetivo.Publico, nameof(RolIngreso.Cobrador), "actor-inexistente-" + Guid.NewGuid().ToString("N")));
    Verificar(error is ActorAdministrativoInexistenteException, "a missing actor is rejected (ActorAdministrativoInexistenteException, mapped to 401)");
    Verificar(await f.EstadoAsync(objetivo) == antes && await f.AuditoriasTotalesAsync() == totalAntes,
        "the missing-actor rejection leaves usuario_rol and auditoria_administrativa unchanged");
}

// (e) Un rol desconocido se rechaza sin cambiar datos.
static async Task RolDesconocidoAsync(Fixture f)
{
    var objetivo = await f.NuevoUsuarioAsync(nameof(RolIngreso.Pasajero));
    var antes = await f.EstadoAsync(objetivo);
    var totalAntes = await f.AuditoriasTotalesAsync();
    var error = await Capturar(() => f.AsignarAsync(objetivo.Publico, "RolInexistente", f.AdminA.Publico));
    Verificar(error is RolNoDisponibleException, "an unknown role is rejected (RolNoDisponibleException, mapped to 409)");
    Verificar(await f.EstadoAsync(objetivo) == antes && await f.AuditoriasTotalesAsync() == totalAntes,
        "the unknown-role rejection leaves usuario_rol and auditoria_administrativa unchanged");
}

static async Task<Exception?> Capturar(Func<Task> accion)
{
    try { await accion(); return null; }
    catch (Exception e) { return e; }
}

static void Verificar(bool condicion, string afirmacion)
{
    if (!condicion) throw new HarnessFailure(afirmacion);
    Console.WriteLine($"PASS: {afirmacion}");
}

// Envuelve el repositorio real para intercalar un cambio de rol durante el ingreso.
sealed class CuentasConCambio(ICuentasRepository real, Func<Task> cambiar, bool antesDeLeerElRol) : ICuentasRepository
{
    public async Task<string[]> ConsultarRolesAsync(string usuarioId)
    {
        if (antesDeLeerElRol) await cambiar();
        var roles = await real.ConsultarRolesAsync(usuarioId);
        if (!antesDeLeerElRol) await cambiar();
        return roles;
    }
    public Task<Rol> CrearRolAsync(RolIngreso nombre) => real.CrearRolAsync(nombre);
    public Task<Rol?> BuscarRolAsync(RolIngreso nombre) => real.BuscarRolAsync(nombre);
    public Task<Usuario> CrearUsuarioAsync(string nombre, string correo, string contrasena, string rolId) => real.CrearUsuarioAsync(nombre, correo, contrasena, rolId);
    public Task<Usuario?> BuscarPorCorreoAsync(string correo) => real.BuscarPorCorreoAsync(correo);
    public Task<Usuario?> BuscarPorIdAsync(string usuarioId) => real.BuscarPorIdAsync(usuarioId);
}

sealed record UsuarioPrueba(string Id, string Publico);

sealed record EstadoUsuario(int Membresias, string? Rol, int Auditorias, int Version);

sealed class Fixture
{
    public const int Repeticiones = 5;

    public required string Conexion { get; init; }
    public required string Password { get; init; }
    public required string Sufijo { get; init; }
    public required UsuarioPrueba AdminA { get; init; }
    public required UsuarioPrueba AdminB { get; init; }

    public static async Task<Fixture> CrearAsync(string conexion, string password)
    {
        var sufijo = Guid.NewGuid().ToString("N")[..12];
        var f = new Fixture { Conexion = conexion, Password = password, Sufijo = sufijo, AdminA = new("", ""), AdminB = new("", "") };
        // Dos administradores propios (GUID aislado): AdminA actúa y AdminB garantiza que siempre hay otro administrador.
        var a = await f.NuevoUsuarioAsync(nameof(RolIngreso.Administrador));
        var b = await f.NuevoUsuarioAsync(nameof(RolIngreso.Administrador));
        return new Fixture { Conexion = conexion, Password = password, Sufijo = sufijo, AdminA = a, AdminB = b };
    }

    public async Task<UsuarioPrueba> NuevoUsuarioAsync(string rolNombre)
    {
        await using var contexto = Crear();
        var cuentas = new CuentasRepository(contexto, new ContadoresRepository(contexto, new Correlativo()), new PasswordHasher<Usuario>());
        var nombre = Enum.Parse<RolIngreso>(rolNombre);
        var rol = await contexto.Roles.FirstOrDefaultAsync(r => r.Nombre == rolNombre) ?? await cuentas.CrearRolAsync(nombre);
        var usuario = await cuentas.CrearUsuarioAsync("Prueba", $"admin.roles.{Guid.NewGuid():N}@example.test", Password, rol.Identificador);
        return new UsuarioPrueba(usuario.Identificador, usuario.IdentificadorPublico);
    }

    public async Task<AsignacionRolRegistro> AsignarAsync(string objetivoPublico, string rol, string actorPublico)
    {
        await using var contexto = Crear();
        return await new UsuariosAdministracionRepository(contexto).AsignarRolAsync(objetivoPublico, rol, actorPublico, DateTime.UtcNow, CancellationToken.None);
    }

    public async Task<EstadoUsuario> EstadoAsync(UsuarioPrueba usuario)
    {
        await using var contexto = Crear();
        var roles = await (from m in contexto.UsuariosRoles.AsNoTracking()
                           join r in contexto.Roles.AsNoTracking() on m.RolId equals r.Identificador
                           where m.UsuarioId == usuario.Id
                           select r.Nombre).ToListAsync();
        var auditorias = await contexto.AuditoriasAdministrativas.AsNoTracking().CountAsync(a => a.IdentificadorPublicoObjetivo == usuario.Publico);
        var version = await contexto.Usuarios.AsNoTracking().Where(u => u.Identificador == usuario.Id).Select(u => u.VersionCredencial).SingleAsync();
        return new EstadoUsuario(roles.Count, roles.SingleOrDefault(), auditorias, version);
    }

    public async Task<List<string>> DetallesAuditoriaAsync(UsuarioPrueba usuario)
    {
        await using var contexto = Crear();
        return await contexto.AuditoriasAdministrativas.AsNoTracking().Where(a => a.IdentificadorPublicoObjetivo == usuario.Publico).Select(a => a.DetalleSeguro).ToListAsync();
    }

    public BerrutiDbContext CrearContexto() => Crear();

    // Cada operación del catálogo usa su propio DbContext/repositorio reales, como una petición HTTP.
    public async Task<T> CatalogoAsync<T>(Func<BerrutiDbContext, Task<T>> operacion)
    {
        await using var contexto = Crear();
        return await operacion(contexto);
    }

    public async Task<bool> ExisteAsync(Func<BerrutiDbContext, Task<bool>> consulta) => await CatalogoAsync(consulta);

    public async Task<int> ContarAsync(Func<BerrutiDbContext, Task<int>> consulta) => await CatalogoAsync(consulta);

    public async Task<List<AuditoriaAdministrativa>> AuditoriasCatalogoAsync(string recurso, string objetivo)
    {
        await using var contexto = Crear();
        return await contexto.AuditoriasAdministrativas.AsNoTracking().Where(a => a.Recurso == recurso && a.IdentificadorPublicoObjetivo == objetivo).ToListAsync();
    }

    public async Task<int> AuditoriasTotalesAsync()
    {
        await using var contexto = Crear();
        return await contexto.AuditoriasAdministrativas.AsNoTracking().CountAsync();
    }

    public async Task<string> RolIdAsync(string nombre)
    {
        await using var contexto = Crear();
        return await contexto.Roles.AsNoTracking().Where(r => r.Nombre == nombre).Select(r => r.Identificador).SingleAsync();
    }

    // Cambio directo de usuario_rol, solo para aislar/restaurar el caso del último administrador (no pasa por el repositorio).
    public async Task CambiarRolCrudoAsync(string usuarioId, string rolId)
    {
        await using var contexto = Crear();
        await contexto.Database.ExecuteSqlInterpolatedAsync($"UPDATE usuario_rol SET rol_id = {rolId} WHERE usuario_id = {usuarioId}");
    }

    BerrutiDbContext Crear() =>
        new(new DbContextOptionsBuilder<BerrutiDbContext>().UseMySQL(Conexion).AddInterceptors(new EsperaBloqueoInterceptor()).Options);
}

sealed class HarnessFailure(string message) : Exception(message);

sealed class CatalogoFijo(DatosCatalogo datos) : ICatalogoRepository
{
    public Task<DatosCatalogo> ObtenerAsync() => Task.FromResult(datos);
}
