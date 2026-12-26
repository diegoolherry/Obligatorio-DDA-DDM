using API_Berruti.Data;
using API_Berruti.DTOs.Authentication;
using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Authentication;
using API_Berruti.Models.Location;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Repositories.Operational;
using API_Berruti.Security.Authentication;
using API_Berruti.Services.Identifiers;
using API_Berruti.Services.Location;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;

// MVP-006 T2b (y F-B de T2a): comprobaciones contra MySQL real del descuento atómico de abonos y de los caminos reales
// de AbonosRepository. Usa SOLO la base de prueba dedicada de compras (berruticomprastests / berruti_purchase_test,
// loopback, la misma pareja que MySqlPurchase y MySqlTicketValidation). Esa base ya debe estar preparada con
// `tests/MySqlPurchase --prepare` (cuentas, contadores). Si se preparó antes de la migración AbonosAsignacion, `--prepare`
// de este proyecto aplica solo esa migración pendiente; lo mismo con ValidacionesProcesadas (MVP-006 L18, idValidacion) y con AuditoriaAdministrativa (MVP-007, auditoria_administrativa). Escribe filas de prueba que se conservan: no hay limpieza.
// Sin los dos flags no se lee ninguna variable ni se abre ninguna conexión.
const string uso = "Sin argumentos o --plan: solo muestra el plan. --prepare --allow-test-db-writes aplica solo las migraciones pendientes AbonosAsignacion, ValidacionesProcesadas, AuditoriaAdministrativa, CorreoSaliente y/o RecuperacionContrasena (en ese orden) a la base de prueba dedicada ya preparada. --run --allow-test-db-writes ejecuta las comprobaciones. Variables: BERUTI_MYSQL_PURCHASE_TEST_CONNECTION, DemoSeed__Contrasena.";

if (args.Length == 0 || args.SequenceEqual(["--plan"]))
{
    Console.WriteLine("PLANNED ONLY: no environment secrets read, DbContext created, SQL executed, or tests run.");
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
    Console.WriteLine("MySQL abono checks passed. Test rows were intentionally retained.");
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

// Solo aplica las migraciones de este corte (AbonosAsignacion y ValidacionesProcesadas, en ese orden) sobre una base ya
// preparada: ni crea esquema desde cero ni toca otras migraciones.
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
        Console.WriteLine("Nothing to prepare: no pending migrations (AbonosAsignacion, ValidacionesProcesadas, AuditoriaAdministrativa, CorreoSaliente and RecuperacionContrasena are already applied).");
        return;
    }
    // Lista cerrada: lo pendiente debe ser una secuencia contigua y en orden de [AbonosAsignacion, ValidacionesProcesadas,
    // AuditoriaAdministrativa]; cualquier otra migración pendiente se rehúsa.
    string[] permitidas = ["AbonosAsignacion", "ValidacionesProcesadas", "AuditoriaAdministrativa", "CorreoSaliente", "RecuperacionContrasena"];
    var nombres = pendientes.Select(m => m[(m.IndexOf('_') + 1)..]).ToArray();
    var esperadas = Enumerable.Range(0, permitidas.Length)
        .SelectMany(inicio => Enumerable.Range(1, permitidas.Length - inicio).Select(largo => permitidas[inicio..(inicio + largo)]));
    if (!esperadas.Any(e => nombres.SequenceEqual(e)))
        throw new HarnessFailure("prepare refused: the only pending migrations allowed are AbonosAsignacion, ValidacionesProcesadas, AuditoriaAdministrativa, CorreoSaliente and RecuperacionContrasena (a contiguous run, in that order); no cleanup was attempted");
    await contexto.Database.MigrateAsync();
    Console.WriteLine($"Applied pending migrations {string.Join(", ", nombres)}. No password, token, connection string, or QR value was printed.");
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
        comando.CommandText = "SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME IN ('abono', 'asignacion_abonos', 'validacion_procesada', 'auditoria_administrativa')";
        Verificar(Convert.ToInt64(await comando.ExecuteScalarAsync()) == 4, "AbonosAsignacion, ValidacionesProcesadas and AuditoriaAdministrativa migrations are applied (run --prepare if not)");
    }

    var zona = TimeZoneInfo.FindSystemTimeZoneById("America/Montevideo");
    var mes = FabricaAbonos.PrimerDiaDelMes(DateTime.UtcNow, zona);
    var f = await Fixture.CrearAsync(conexion, password, zona, mes);

    await ValidacionAsync(f);
    await RepositorioAsync(f);
    await AuditoriaAsync(f);
}

// ---------- T2b: descuento atómico contra MySQL real ----------
static async Task ValidacionAsync(Fixture f)
{
    // Conjunto normal de 20 unidades: Ombúes–Radial (abono 1) y Radial–Colonia (abono 2).
    var pasajero = await f.NuevoPasajeroAsync();
    var conjunto = await f.SembrarAsync(pasajero, f.Mes, 20);
    var (qr1, qr2) = (conjunto.Abonos[0].QrOpaco, conjunto.Abonos[1].QrOpaco);

    var valido = await f.EscanearAsync(qr1, f.ServicioP1P2);
    Verificar(valido.Tipo == TipoCodigoValidado.Abono && valido.Abono?.Resultado == ResultadoValidacionAbono.Valido
        && valido.Abono.Saldo == 19 && valido.Abono.Iniciales == 20, "valid scan reports saldo 19 of 20");
    Verificar((await f.LeerAbonoAsync(qr1)).Saldo == 19 && (await f.LeerAbonoAsync(qr2)).Saldo == 20,
        "valid scan discounts exactly one unit of that abono only; the other abono of the set is unchanged");
    var vuelta = await f.EscanearAsync(qr1, f.ServicioP2P1);
    Verificar(vuelta.Abono?.Resultado == ResultadoValidacionAbono.Valido && (await f.LeerAbonoAsync(qr1)).Saldo == 18,
        "the same stop pair is valid in the opposite direction (RN-13)");
    var otroTramo = await f.EscanearAsync(qr1, f.ServicioP2P3);
    Verificar(otroTramo.Abono?.Resultado == ResultadoValidacionAbono.TramoIncorrecto && (await f.LeerAbonoAsync(qr1)).Saldo == 18,
        "wrong segment is reported and the balance is unchanged");
    var segundoAbono = await f.EscanearAsync(qr2, f.ServicioP2P3);
    Verificar(segundoAbono.Abono?.Resultado == ResultadoValidacionAbono.Valido && (await f.LeerAbonoAsync(qr2)).Saldo == 19
        && (await f.LeerAbonoAsync(qr1)).Saldo == 18, "the second abono is discounted only in its own segment");
    var inexistente = await f.EscanearAsync(new string('Z', 64), f.ServicioP1P2);
    Verificar(inexistente.Tipo == TipoCodigoValidado.Ticket && inexistente.Resultado == ResultadoValidacion.CodigoInexistente, "unknown code is reported");
    var minusculas = await f.EscanearAsync(qr1.ToLowerInvariant(), f.ServicioP1P2);
    Verificar(minusculas.Resultado == ResultadoValidacion.CodigoInexistente && (await f.LeerAbonoAsync(qr1)).Saldo == 18,
        "QR comparison is case-sensitive (ascii_bin): a different-case code does not discount");
    var sinAsignar = await Capturar(() => f.EscanearAsync(qr1, f.ServicioP1P2, f.CobradorSinAsignarPublico));
    Verificar(sinAsignar is CobradorNoAsignadoException && (await f.LeerAbonoAsync(qr1)).Saldo == 18,
        "an unassigned collector is rejected (CobradorNoAsignadoException) and the balance is unchanged");

    // Rechazos: suspendido (y reactivado), mes pasado, mes futuro, reemplazado, agotado.
    var suspendida = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes, 5);
    var qrSusp = suspendida.Abonos[0].QrOpaco;
    Verificar(await f.Repositorio(r => r.EstablecerSuspensionAsync(suspendida.Asignacion.Id, true, f.CobradorPublico, "objetivo-publico-prueba", DateTime.UtcNow)), "suspension writes one row");
    var rechazoSusp = await f.EscanearAsync(qrSusp, f.ServicioP1P2);
    Verificar(rechazoSusp.Abono?.Resultado == ResultadoValidacionAbono.Suspendido && (await f.LeerAbonoAsync(qrSusp)).Saldo == 5,
        "suspended set is rejected and the balance is unchanged");
    Verificar(await f.Repositorio(r => r.EstablecerSuspensionAsync(suspendida.Asignacion.Id, false, f.CobradorPublico, "objetivo-publico-prueba", DateTime.UtcNow)), "reactivation writes one row");
    var reactivado = await f.EscanearAsync(qrSusp, f.ServicioP1P2);
    Verificar(reactivado.Abono?.Resultado == ResultadoValidacionAbono.Valido && (await f.LeerAbonoAsync(qrSusp)).Saldo == 4,
        "after reactivation the abono is valid again");

    var pasado = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes.AddMonths(-1), 5);
    var futuro = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes.AddMonths(1), 5);
    foreach (var (abono, nombre, esperado) in new[]
    {
        (pasado.Abonos[0], "previous month", ResultadoValidacionAbono.Vencido), (futuro.Abonos[0], "future month", ResultadoValidacionAbono.NoVigente)
    })
    {
        var r = await f.EscanearAsync(abono.QrOpaco, f.ServicioP1P2);
        Verificar(r.Abono?.Resultado == esperado && (await f.LeerAbonoAsync(abono.QrOpaco)).Saldo == 5,
            $"{nombre}: reported {esperado} and the balance is unchanged");
    }

    var aReemplazar = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes, 5);
    var nueva = FabricaAbonos.Construir(aReemplazar.Asignacion.PasajeroId, f.Pares, f.Mes, 5, 2, DateTime.UtcNow);
    Verificar(await f.Repositorio(r => r.ReemplazarAsync(aReemplazar.Asignacion.Id, nueva.Asignacion, nueva.Abonos, DateTime.UtcNow, f.CobradorPublico, "objetivo-publico-prueba")) == ResultadoReemplazo.Reemplazado,
        "renewal replaces the set");
    var reemplazado = await f.EscanearAsync(aReemplazar.Abonos[0].QrOpaco, f.ServicioP1P2);
    Verificar(reemplazado.Abono?.Resultado == ResultadoValidacionAbono.Vencido && (await f.LeerAbonoAsync(aReemplazar.Abonos[0].QrOpaco)).Saldo == 5,
        "a replaced set is rejected (vencido) and keeps its balance");
    var delNuevo = await f.EscanearAsync(nueva.Abonos[0].QrOpaco, f.ServicioP1P2);
    Verificar(delNuevo.Abono?.Resultado == ResultadoValidacionAbono.Valido && delNuevo.Abono.Saldo == 4, "the renewing set is the one that validates");

    var unica = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes, 1);
    var ultima = await f.EscanearAsync(unica.Abonos[0].QrOpaco, f.ServicioP1P2);
    var agotado = await f.EscanearAsync(unica.Abonos[0].QrOpaco, f.ServicioP1P2);
    Verificar(ultima.Abono?.Resultado == ResultadoValidacionAbono.Valido && ultima.Abono.Saldo == 0
        && agotado.Abono?.Resultado == ResultadoValidacionAbono.SinSaldo && (await f.LeerAbonoAsync(unica.Abonos[0].QrOpaco)).Saldo == 0,
        "the last unit is valid, the next scan is sinSaldo and the balance stays 0");

    // (a) N escaneos simultáneos sobre un abono de una unidad: exactamente un válido, saldo 0, nunca negativo.
    for (var ronda = 1; ronda <= 5; ronda++)
    {
        var uno = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes, 1);
        var qr = uno.Abonos[0].QrOpaco;
        var resultados = await Simultaneos(8, () => f.EscanearAsync(qr, f.ServicioP1P2));
        Verificar(resultados.Count(r => r.Abono?.Resultado == ResultadoValidacionAbono.Valido) == 1
            && resultados.Count(r => r.Abono?.Resultado == ResultadoValidacionAbono.SinSaldo) == 7,
            $"round {ronda}: eight concurrent scans on one unit -> exactly one válido and seven sinSaldo");
        Verificar((await f.LeerAbonoAsync(qr)).Saldo == 0, $"round {ronda}: balance ends at 0, never negative");
    }

    // (b) escaneos simultáneos con saldo k: exactamente k éxitos, cada uno con su propio saldo restante.
    foreach (var (unidades, escaneos) in new[] { (3, 8), (7, 12) })
    {
        var conK = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes, unidades);
        var qr = conK.Abonos[0].QrOpaco;
        var resultados = await Simultaneos(escaneos, () => f.EscanearAsync(qr, f.ServicioP1P2));
        var validos = resultados.Where(r => r.Abono?.Resultado == ResultadoValidacionAbono.Valido).ToList();
        Verificar(validos.Count == unidades && resultados.Count(r => r.Abono?.Resultado == ResultadoValidacionAbono.SinSaldo) == escaneos - unidades,
            $"{escaneos} concurrent scans with saldo {unidades} -> exactly {unidades} válidos and the rest sinSaldo");
        Verificar(validos.Select(r => r.Abono!.Saldo).OrderBy(x => x).SequenceEqual(Enumerable.Range(0, unidades)) && (await f.LeerAbonoAsync(qr)).Saldo == 0,
            $"saldo {unidades}: every success reports a distinct remaining balance and the row ends at 0");
    }

    // Dos abonos del mismo conjunto, cada uno con su propio tramo, a la vez: cada uno consume solo lo suyo.
    var par = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes, 2);
    var mezcla = await Task.WhenAll(
        Simultaneos(6, () => f.EscanearAsync(par.Abonos[0].QrOpaco, f.ServicioP1P2)),
        Simultaneos(6, () => f.EscanearAsync(par.Abonos[1].QrOpaco, f.ServicioP2P3)));
    Verificar(mezcla.All(g => g.Count(r => r.Abono?.Resultado == ResultadoValidacionAbono.Valido) == 2)
        && (await f.LeerAbonoAsync(par.Abonos[0].QrOpaco)).Saldo == 0 && (await f.LeerAbonoAsync(par.Abonos[1].QrOpaco)).Saldo == 0,
        "two abonos of one set scanned concurrently: each yields exactly its own two successes");

    // Escaneos simultáneos con una suspensión: lo descontado coincide exactamente con los válidos y nunca hay saldo negativo.
    var carrera = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes, 10);
    var qrCarrera = carrera.Abonos[0].QrOpaco;
    var inicio = new TaskCompletionSource();
    var escaneosCarrera = Enumerable.Range(0, 8).Select(_ => Task.Run(async () => { await inicio.Task; return await f.EscanearAsync(qrCarrera, f.ServicioP1P2); })).ToList();
    var suspension = Task.Run(async () => { await inicio.Task; await f.Repositorio(r => r.EstablecerSuspensionAsync(carrera.Asignacion.Id, true, f.CobradorPublico, "objetivo-publico-prueba", DateTime.UtcNow)); });
    inicio.SetResult();
    var resultadosCarrera = await Task.WhenAll(escaneosCarrera);
    await suspension;
    var saldoFinal = (await f.LeerAbonoAsync(qrCarrera)).Saldo;
    Verificar(saldoFinal >= 0 && 10 - saldoFinal == resultadosCarrera.Count(r => r.Abono?.Resultado == ResultadoValidacionAbono.Valido),
        "scans racing a suspension: units discounted equal the válido results and the balance is never negative");
    Verificar((await f.EscanearAsync(qrCarrera, f.ServicioP1P2)).Abono?.Resultado == ResultadoValidacionAbono.Suspendido && (await f.LeerAbonoAsync(qrCarrera)).Saldo == saldoFinal,
        "after the suspension commits every scan is rejected and the balance no longer changes");

    await IdempotenciaAsync(f);
    await IdempotenciaTicketAsync(f);
}

// ---------- MVP-006 L18: idValidacion contra MySQL real ----------
static async Task IdempotenciaAsync(Fixture f)
{
    static string Cuerpo(ResultadoValidacionTicketDto r) => System.Text.Json.JsonSerializer.Serialize(r);

    // N solicitudes simultáneas con el mismo idValidacion sobre un abono: exactamente una unidad descontada y todas iguales.
    for (var ronda = 1; ronda <= 3; ronda++)
    {
        var conjunto = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes, 5);
        var qr = conjunto.Abonos[0].QrOpaco;
        var id = Guid.NewGuid().ToString("D");
        var respuestas = await Simultaneos(8, () => f.EscanearAsync(qr, f.ServicioP1P2, idValidacion: id));
        Verificar(respuestas.All(r => r.Abono?.Resultado == ResultadoValidacionAbono.Valido && r.Abono.Saldo == 4),
            $"round {ronda}: eight concurrent scans with the same idValidacion all report válido with saldo 4");
        Verificar(respuestas.Select(Cuerpo).Distinct().Count() == 1, $"round {ronda}: all eight responses are identical");
        Verificar((await f.LeerAbonoAsync(qr)).Saldo == 4, $"round {ronda}: exactly one unit was discounted (5 -> 4)");
        Verificar(await f.ContarAsync("SELECT COUNT(*) FROM validacion_procesada WHERE id_validacion = @i", ("@i", id)) == 1,
            $"round {ronda}: exactly one idempotency row was stored");
        var despues = await f.EscanearAsync(qr, f.ServicioP1P2, idValidacion: id.ToUpperInvariant());
        Verificar(Cuerpo(despues) == Cuerpo(respuestas[0]) && (await f.LeerAbonoAsync(qr)).Saldo == 4,
            $"round {ronda}: a later retry (same id in upper case) returns the stored body and discounts nothing");
    }

    // Una clave por escaneo: ocho claves distintas simultáneas con saldo 3 -> exactamente tres válidos.
    var tres = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes, 3);
    var respuestasDistintas = await Simultaneos(8, () => f.EscanearAsync(tres.Abonos[0].QrOpaco, f.ServicioP1P2, idValidacion: Guid.NewGuid().ToString("D")));
    Verificar(respuestasDistintas.Count(r => r.Abono?.Resultado == ResultadoValidacionAbono.Valido) == 3
        && respuestasDistintas.Count(r => r.Abono?.Resultado == ResultadoValidacionAbono.SinSaldo) == 5 && (await f.LeerAbonoAsync(tres.Abonos[0].QrOpaco)).Saldo == 0,
        "eight concurrent scans with distinct idValidacion and saldo 3 -> exactly three válidos, five sinSaldo, balance 0");

    // Un rechazo también se guarda y se repite igual.
    var agotado = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes, 1);
    var qrAgotado = agotado.Abonos[0].QrOpaco;
    await f.EscanearAsync(qrAgotado, f.ServicioP1P2);
    var idRechazo = Guid.NewGuid().ToString("D");
    var rechazo = await f.EscanearAsync(qrAgotado, f.ServicioP1P2, idValidacion: idRechazo);
    var rechazoRepetido = await f.EscanearAsync(qrAgotado, f.ServicioP1P2, idValidacion: idRechazo);
    Verificar(rechazo.Abono?.Resultado == ResultadoValidacionAbono.SinSaldo && Cuerpo(rechazoRepetido) == Cuerpo(rechazo),
        "a stored rejection (sinSaldo) is repeated identically");

    // Otro cobrador con la misma clave -> ValidacionDeOtroCobradorException (409), sin efecto.
    var delOtro = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes, 4);
    var idAjeno = Guid.NewGuid().ToString("D");
    await f.EscanearAsync(delOtro.Abonos[0].QrOpaco, f.ServicioP1P2, idValidacion: idAjeno);
    var conflicto = await Capturar(() => f.EscanearAsync(delOtro.Abonos[0].QrOpaco, f.ServicioP1P2, f.Cobrador2Publico, idAjeno));
    Verificar(conflicto is ValidacionDeOtroCobradorException && (await f.LeerAbonoAsync(delOtro.Abonos[0].QrOpaco)).Saldo == 3,
        "the same idValidacion from another collector is rejected (409) and discounts nothing");

    // Atomicidad: si el efecto falla, la transacción revierte también el registro de la clave y la clave sigue disponible.
    var fallida = Guid.NewGuid().ToString("D");
    var error = await Capturar(() => f.EjecutarIdempotenteAsync(fallida, _ => throw new InvalidOperationException("efecto simulado")));
    Verificar(error is InvalidOperationException && await f.ContarAsync("SELECT COUNT(*) FROM validacion_procesada WHERE id_validacion = @i", ("@i", fallida)) == 0,
        "a failing effect rolls back the idempotency row (the key is not consumed)");
    var reintento = await f.EjecutarIdempotenteAsync(fallida, _ => Task.FromResult("{}"));
    Verificar(!reintento.Repetida && await f.ContarAsync("SELECT COUNT(*) FROM validacion_procesada WHERE id_validacion = @i", ("@i", fallida)) == 1,
        "after the rollback the same key runs again and is stored");

    // Sin idValidacion no se guarda nada y cada escaneo descuenta.
    var sinId = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes, 3);
    var filasAntes = await f.ContarAsync("SELECT COUNT(*) FROM validacion_procesada");
    await f.EscanearAsync(sinId.Abonos[0].QrOpaco, f.ServicioP1P2);
    await f.EscanearAsync(sinId.Abonos[0].QrOpaco, f.ServicioP1P2);
    Verificar((await f.LeerAbonoAsync(sinId.Abonos[0].QrOpaco)).Saldo == 1 && await f.ContarAsync("SELECT COUNT(*) FROM validacion_procesada") == filasAntes,
        "scans without idValidacion keep discounting one unit each and store no idempotency row");
}

// ---------- MVP-006 L18/L19: idValidacion sobre TICKETS contra MySQL real (READ COMMITTED + transacción compartida) ----------
static async Task IdempotenciaTicketAsync(Fixture f)
{
    static string Cuerpo(ResultadoValidacionTicketDto r) => System.Text.Json.JsonSerializer.Serialize(r);

    // (a) N solicitudes simultáneas con el mismo idValidacion sobre un ticket: un solo consumo y todas las respuestas iguales.
    for (var ronda = 1; ronda <= 3; ronda++)
    {
        var qr = await f.SembrarTicketAsync(await f.NuevoPasajeroAsync(), f.ServicioP1P2);
        var id = Guid.NewGuid().ToString("D");
        var respuestas = await Simultaneos(8, () => f.EscanearAsync(qr, f.ServicioP1P2, idValidacion: id));
        Verificar(respuestas.All(r => r.Tipo == TipoCodigoValidado.Ticket && r.Resultado == ResultadoValidacion.Valido && r.UsadoUtc is not null),
            $"ticket round {ronda}: eight concurrent scans with the same idValidacion all report válido");
        Verificar(respuestas.Select(Cuerpo).Distinct().Count() == 1, $"ticket round {ronda}: all eight responses are identical");
        var uso = await f.LeerTicketAsync(qr);
        Verificar(uso.UsadoUtc is not null && uso.ValidadoPor == f.CobradorId && await f.ContarAsync("SELECT COUNT(*) FROM ticket WHERE qr_opaco = @q AND usado_utc IS NOT NULL", ("@q", qr)) == 1,
            $"ticket round {ronda}: the ticket was consumed exactly once by the collector");
        Verificar(await f.ContarAsync("SELECT COUNT(*) FROM validacion_procesada WHERE id_validacion = @i", ("@i", id)) == 1,
            $"ticket round {ronda}: exactly one idempotency row was stored");
        // (c) repetición con la misma clave tras terminar: la respuesta guardada, aunque el ticket ya esté usado.
        var despues = await f.EscanearAsync(qr, f.ServicioP1P2, idValidacion: id.ToUpperInvariant());
        Verificar(despues.Resultado == ResultadoValidacion.Valido && Cuerpo(despues) == Cuerpo(respuestas[0]) && (await f.LeerTicketAsync(qr)).UsadoUtc == uso.UsadoUtc,
            $"ticket round {ronda}: a later retry with the same id returns the stored válido and changes nothing");
        var sinClave = await f.EscanearAsync(qr, f.ServicioP1P2);
        Verificar(sinClave.Resultado == ResultadoValidacion.YaUtilizado, $"ticket round {ronda}: a scan without idValidacion after the consumption is yaUtilizado");
    }

    // (b) ids distintos simultáneos sobre un ticket: exactamente un válido y el resto yaUtilizado.
    for (var ronda = 1; ronda <= 3; ronda++)
    {
        var qr = await f.SembrarTicketAsync(await f.NuevoPasajeroAsync(), f.ServicioP1P2);
        var ids = Enumerable.Range(0, 8).Select(_ => Guid.NewGuid().ToString("D")).ToArray();
        var siguiente = -1;
        var respuestas = await Simultaneos(8, () => f.EscanearAsync(qr, f.ServicioP1P2, idValidacion: ids[Interlocked.Increment(ref siguiente)]));
        Verificar(respuestas.Count(r => r.Resultado == ResultadoValidacion.Valido) == 1 && respuestas.Count(r => r.Resultado == ResultadoValidacion.YaUtilizado) == 7,
            $"ticket distinct ids round {ronda}: eight concurrent scans -> exactly one válido and seven yaUtilizado");
        var uso = await f.LeerTicketAsync(qr);
        Verificar(uso.UsadoUtc is not null && respuestas.Where(r => r.Resultado == ResultadoValidacion.YaUtilizado).All(r => r.UsadoUtc is not null),
            $"ticket distinct ids round {ronda}: the ticket is used once and every yaUtilizado reports the first use");
        var guardadas = 0L;
        foreach (var id in ids) guardadas += await f.ContarAsync("SELECT COUNT(*) FROM validacion_procesada WHERE id_validacion = @i AND cobrador_id = @c", ("@i", id), ("@c", f.CobradorId));
        Verificar(guardadas == 8, $"ticket distinct ids round {ronda}: each of the eight scans stored its own idempotency row");
    }
}

// ---------- F-B: caminos reales de AbonosRepository ----------
static async Task RepositorioAsync(Fixture f)
{
    // Un solo conjunto vigente por pasajero + itinerario + mes, también con asignaciones simultáneas.
    var pasajero = await f.NuevoPasajeroAsync();
    var intentos = await Simultaneos(8, async () =>
    {
        var (asignacion, abonos) = FabricaAbonos.Construir(pasajero.Id, f.Pares, f.Mes, 20, 1, DateTime.UtcNow);
        try { return (Guardado: (bool?)await f.Repositorio(r => r.CrearAsync(asignacion, abonos, f.AdministradorPublico, "objetivo-publico-prueba", DateTime.UtcNow)), Error: (Exception?)null); }
        catch (Exception e) { return (Guardado: (bool?)null, Error: (Exception?)e); }
    });
    Verificar(intentos.Count(x => x.Guardado == true) == 1, "eight concurrent assignments of the same passenger, itinerary and month: exactly one is saved");
    Verificar(intentos.Where(x => x.Guardado != true).All(x => x.Guardado == false || (x.Error is not null && AbonosEscrituraConcurrenteException.EsBloqueoOInterbloqueo(x.Error))),
        "every other concurrent assignment is rejected as a duplicate (or aborted by a MySQL lock/deadlock error), never a partial write");
    var conjuntos = await f.ContarAsync("SELECT COUNT(*) FROM asignacion_abonos WHERE pasajero_id = @p", ("@p", pasajero.Id));
    var abonosGuardados = await f.ContarAsync("SELECT COUNT(*) FROM abono a JOIN asignacion_abonos s ON s.asignacion_id = a.asignacion_id WHERE s.pasajero_id = @p", ("@p", pasajero.Id));
    Verificar(conjuntos == 1 && abonosGuardados == 2, "the database holds exactly one set with its two abonos (no orphan abonos from losers)");
    var duplicado = FabricaAbonos.Construir(pasajero.Id, f.Pares, f.Mes, 20, 1, DateTime.UtcNow);
    Verificar(!await f.Repositorio(r => r.CrearAsync(duplicado.Asignacion, duplicado.Abonos, f.AdministradorPublico, "objetivo-publico-prueba", DateTime.UtcNow)) && await f.ContarAsync("SELECT COUNT(*) FROM abono a JOIN asignacion_abonos s ON s.asignacion_id = a.asignacion_id WHERE s.pasajero_id = @p", ("@p", pasajero.Id)) == 2,
        "a later duplicate assignment returns false and saves nothing");
    var reverso = FabricaAbonos.Construir(pasajero.Id, [(f.P3, f.P2), (f.P2, f.P1)], f.Mes, 20, 1, DateTime.UtcNow);
    Verificar(reverso.Asignacion.ClaveItinerario == duplicado.Asignacion.ClaveItinerario && !await f.Repositorio(r => r.CrearAsync(reverso.Asignacion, reverso.Abonos, f.AdministradorPublico, "objetivo-publico-prueba", DateTime.UtcNow)),
        "the reverse direction is the same itinerary (same key) and is rejected by the unique index");

    // Renovaciones simultáneas del mismo conjunto: gana una sola; el índice deja un único conjunto vigente.
    var origen = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes, 20);
    var renovaciones = await Simultaneos(8, async () =>
    {
        var nueva = FabricaAbonos.Construir(origen.Asignacion.PasajeroId, f.Pares, f.Mes, 30, 2, DateTime.UtcNow);
        try { return (Resultado: (ResultadoReemplazo?)await f.Repositorio(r => r.ReemplazarAsync(origen.Asignacion.Id, nueva.Asignacion, nueva.Abonos, DateTime.UtcNow, f.AdministradorPublico, "objetivo-publico-prueba")), Error: (Exception?)null); }
        catch (Exception e) { return (Resultado: (ResultadoReemplazo?)null, Error: (Exception?)e); }
    });
    Verificar(renovaciones.Count(x => x.Resultado == ResultadoReemplazo.Reemplazado) == 1, "eight concurrent renewals of one set: exactly one wins");
    Verificar(renovaciones.Where(x => x.Resultado != ResultadoReemplazo.Reemplazado).All(x =>
            x.Resultado is ResultadoReemplazo.YaReemplazado or ResultadoReemplazo.ItinerarioDuplicado
            || (x.Error is not null && AbonosEscrituraConcurrenteException.EsBloqueoOInterbloqueo(x.Error))),
        "the losing renewals are YaReemplazado/ItinerarioDuplicado or a MySQL lock error, never a second replacement");
    var pasajeroOrigen = origen.Asignacion.PasajeroId;
    Verificar(await f.ContarAsync("SELECT COUNT(*) FROM asignacion_abonos WHERE pasajero_id = @p AND vigente = 1", ("@p", pasajeroOrigen)) == 1
        && await f.ContarAsync("SELECT COUNT(*) FROM asignacion_abonos WHERE asignacion_id = @a AND vigente IS NULL AND reemplazada_utc IS NOT NULL", ("@a", origen.Asignacion.Id)) == 1
        && await f.ContarAsync("SELECT COUNT(*) FROM asignacion_abonos WHERE pasajero_id = @p", ("@p", pasajeroOrigen)) == 2,
        "after the renewals: one vigente set, the replaced one is marked (vigente NULL, reemplazada_utc set) and no extra sets exist");

    // Reemplazar un conjunto suspendido, y hacia un mes que ya tiene conjunto, no cambia nada.
    var suspendido = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes, 20);
    await f.Repositorio(r => r.EstablecerSuspensionAsync(suspendido.Asignacion.Id, true, f.AdministradorPublico, "objetivo-publico-prueba", DateTime.UtcNow));
    var paraSuspendido = FabricaAbonos.Construir(suspendido.Asignacion.PasajeroId, f.Pares, f.Mes, 20, 2, DateTime.UtcNow);
    Verificar(await f.Repositorio(r => r.ReemplazarAsync(suspendido.Asignacion.Id, paraSuspendido.Asignacion, paraSuspendido.Abonos, DateTime.UtcNow, f.AdministradorPublico, "objetivo-publico-prueba")) == ResultadoReemplazo.YaReemplazado
        && await f.ContarAsync("SELECT COUNT(*) FROM asignacion_abonos WHERE pasajero_id = @p", ("@p", suspendido.Asignacion.PasajeroId)) == 1,
        "renewing a suspended set is refused and creates nothing");
    var enMes = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes, 20);
    await f.SembrarEnAsync(enMes.Asignacion.PasajeroId, f.Mes.AddMonths(1), 20);
    var haciaMes = FabricaAbonos.Construir(enMes.Asignacion.PasajeroId, f.Pares, f.Mes.AddMonths(1), 20, 2, DateTime.UtcNow);
    Verificar(await f.Repositorio(r => r.ReemplazarAsync(enMes.Asignacion.Id, haciaMes.Asignacion, haciaMes.Abonos, DateTime.UtcNow, f.AdministradorPublico, "objetivo-publico-prueba")) == ResultadoReemplazo.ItinerarioDuplicado
        && await f.ContarAsync("SELECT COUNT(*) FROM asignacion_abonos WHERE asignacion_id = @a AND vigente = 1 AND reemplazada_utc IS NULL", ("@a", enMes.Asignacion.Id)) == 1
        && await f.ContarAsync("SELECT COUNT(*) FROM asignacion_abonos WHERE pasajero_id = @p", ("@p", enMes.Asignacion.PasajeroId)) == 2,
        "renewing into a month that already has the itinerary returns ItinerarioDuplicado, the old set stays vigente and nothing is created");

    // Suspensión: filas afectadas reales.
    var susp = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes, 20);
    Verificar(await f.Repositorio(r => r.EstablecerSuspensionAsync(susp.Asignacion.Id, true, f.AdministradorPublico, "objetivo-publico-prueba", DateTime.UtcNow))
        && await f.ContarAsync("SELECT COUNT(*) FROM asignacion_abonos WHERE asignacion_id = @a AND suspendida = 1", ("@a", susp.Asignacion.Id)) == 1,
        "suspending a vigente set affects one row");
    Verificar(await f.Repositorio(r => r.EstablecerSuspensionAsync(susp.Asignacion.Id, true, f.AdministradorPublico, "objetivo-publico-prueba", DateTime.UtcNow)), "suspending an already suspended set is idempotent (one matched row)");
    Verificar(await f.Repositorio(r => r.EstablecerSuspensionAsync(susp.Asignacion.Id, false, f.AdministradorPublico, "objetivo-publico-prueba", DateTime.UtcNow))
        && await f.ContarAsync("SELECT COUNT(*) FROM asignacion_abonos WHERE asignacion_id = @a AND suspendida = 0", ("@a", susp.Asignacion.Id)) == 1,
        "reactivating affects one row");
    Verificar(!await f.Repositorio(r => r.EstablecerSuspensionAsync(origen.Asignacion.Id, true, f.AdministradorPublico, "objetivo-publico-prueba", DateTime.UtcNow))
        && await f.ContarAsync("SELECT COUNT(*) FROM asignacion_abonos WHERE asignacion_id = @a AND suspendida = 0", ("@a", origen.Asignacion.Id)) == 1,
        "suspending a replaced set affects zero rows (false) and changes nothing");
    Verificar(!await f.Repositorio(r => r.EstablecerSuspensionAsync(Guid.NewGuid().ToString("D"), true, f.AdministradorPublico, "objetivo-publico-prueba", DateTime.UtcNow)), "suspending an unknown set affects zero rows");

    // Lecturas reales: rol Pasajero, vigentes, abonos en orden.
    var correo = await f.Repositorio(r => r.BuscarPasajeroPorCorreoAsync(pasajero.Correo));
    Verificar(correo is not null && correo.Id == pasajero.Id, "the passenger is found by exact email with the Pasajero role filter");
    Verificar(await f.Repositorio(r => r.BuscarPasajeroPorCorreoAsync(f.CobradorCorreo)) is null, "a collector account is not returned as a passenger");
    var vigentes = await f.Repositorio(r => r.ListarVigentesDePasajeroAsync(correo!));
    Verificar(vigentes.Count == 1 && vigentes[0].Abonos.Select(a => a.Orden).SequenceEqual([1, 2]), "the passenger query returns the vigente set with its abonos in order");
    var conReemplazado = await f.Repositorio(r => r.ListarVigentesDePasajeroAsync(new PasajeroAbonos(origen.Asignacion.PasajeroId, "publico-prueba", "x@example.test")));
    Verificar(conReemplazado.Count == 1 && conReemplazado[0].Asignacion.Id != origen.Asignacion.Id && conReemplazado[0].Asignacion.Generacion == 2,
        "replaced sets are not listed");
    Verificar(await f.Repositorio(r => r.BuscarVigenteAsync(pasajero.Id, duplicado.Asignacion.ClaveItinerario, f.Mes)) is not null, "BuscarVigente finds the vigente set by key and month");

    // CHECK / únicos de la base (MySQL >= 8.0.16 los aplica).
    var base1 = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes, 20);
    await f.EjecutarAsync(f.InsertarAbono(base1.Asignacion.Id, 5, 60, 60));
    Verificar(await f.ContarAsync("SELECT COUNT(*) FROM abono WHERE asignacion_id = @a AND orden = 5", ("@a", base1.Asignacion.Id)) == 1,
        "control: a row with iniciales 60 and saldo 60 is accepted");
    foreach (var (orden, iniciales, saldo, nombre) in new[]
    {
        (6, 61, 1, "iniciales 61"), (7, 0, 0, "iniciales 0"), (8, 20, -1, "saldo -1"), (9, 20, 21, "saldo greater than iniciales")
    })
    {
        var rechazo = await Capturar(() => f.EjecutarAsync(f.InsertarAbono(base1.Asignacion.Id, orden, iniciales, saldo)));
        Verificar(EsCheckViolado(rechazo) && await f.ContarAsync("SELECT COUNT(*) FROM abono WHERE asignacion_id = @a AND orden = @o", ("@a", base1.Asignacion.Id), ("@o", orden)) == 0,
            $"CHECK rejects {nombre} and stores nothing (needs MySQL >= 8.0.16)");
    }
    var agotadoQr = base1.Abonos[0].QrOpaco;
    for (var i = 0; i < 20; i++) await f.EjecutarAsync($"UPDATE abono SET saldo = saldo - 1 WHERE qr_opaco = '{agotadoQr}' AND saldo > 0");
    var bajoCero = await Capturar(() => f.EjecutarAsync($"UPDATE abono SET saldo = saldo - 1 WHERE qr_opaco = '{agotadoQr}'"));
    Verificar(EsCheckViolado(bajoCero) && (await f.LeerAbonoAsync(agotadoQr)).Saldo == 0, "an unconditional decrement of an empty abono is rejected by ck_abono_saldo; the balance stays 0");
    var qrDuplicado = await Capturar(() => f.EjecutarAsync($"INSERT INTO abono (abono_id, asignacion_id, orden, extremo_a_id, extremo_b_id, iniciales, saldo, qr_opaco) VALUES ('{Guid.NewGuid():D}', '{base1.Asignacion.Id}', 10, '{f.P1}', '{f.P3}', 20, 20, '{agotadoQr}')"));
    Verificar(EsMySql(qrDuplicado, 1062), "a duplicate qr_opaco is rejected by uq_abono_qr_opaco");
    var vigenteIncoherente = await Capturar(() => f.EjecutarAsync($"UPDATE asignacion_abonos SET vigente = NULL WHERE asignacion_id = '{base1.Asignacion.Id}'"));
    Verificar(EsCheckViolado(vigenteIncoherente) && await f.ContarAsync("SELECT COUNT(*) FROM asignacion_abonos WHERE asignacion_id = @a AND vigente = 1", ("@a", base1.Asignacion.Id)) == 1,
        "ck_asignacion_abonos_vigente rejects vigente NULL without reemplazada_utc");
    var vigenciaInvertida = await Capturar(() => f.EjecutarAsync($"UPDATE asignacion_abonos SET vigente_hasta = DATE_SUB(vigente_desde, INTERVAL 1 DAY) WHERE asignacion_id = '{base1.Asignacion.Id}'"));
    Verificar(EsCheckViolado(vigenciaInvertida), "ck_asignacion_abonos_vigencia rejects an end before the start");
}

// ---------- MVP-007-04: auditoría administrativa atómica contra MySQL real ----------
// Cada comprobación cuenta filas de auditoria_administrativa acotadas a datos propios de la ejecución: el objetivo
// (identificador público) lleva un GUID nuevo, así que no se mezcla con filas de ejecuciones anteriores ni concurrentes.
static async Task AuditoriaAsync(Fixture f)
{
    const string sqlFilas = "SELECT COUNT(*) FROM auditoria_administrativa WHERE identificador_publico_objetivo = @o";
    const string sqlExacta = "SELECT COUNT(*) FROM auditoria_administrativa WHERE identificador_publico_objetivo = @o AND actor_usuario_id = @u AND accion = @a AND recurso = 'asignacion_abonos'";

    // (a) Operación exitosa: exactamente una fila con actor, acción, recurso y objetivo correctos, por cada operación.
    var objetivo = $"objetivo-{Guid.NewGuid():N}";
    var pasajero = await f.NuevoPasajeroAsync();
    var (asignacion, abonos) = FabricaAbonos.Construir(pasajero.Id, f.Pares, f.Mes, 20, 1, DateTime.UtcNow);
    Verificar(await f.Repositorio(r => r.CrearAsync(asignacion, abonos, f.AdministradorPublico, objetivo, DateTime.UtcNow))
        && await f.ContarAsync(sqlFilas, ("@o", objetivo)) == 1
        && await f.ContarAsync(sqlExacta, ("@o", objetivo), ("@u", f.AdministradorId), ("@a", "asignar_abonos")) == 1,
        "audit: a successful assignment writes exactly one audit row (asignar_abonos, asignacion_abonos, the administrator actor and the target)");

    var objetivoRenovar = $"objetivo-{Guid.NewGuid():N}";
    var nueva = FabricaAbonos.Construir(pasajero.Id, f.Pares, f.Mes, 30, 2, DateTime.UtcNow);
    Verificar(await f.Repositorio(r => r.ReemplazarAsync(asignacion.Id, nueva.Asignacion, nueva.Abonos, DateTime.UtcNow, f.AdministradorPublico, objetivoRenovar)) == ResultadoReemplazo.Reemplazado
        && await f.ContarAsync(sqlFilas, ("@o", objetivoRenovar)) == 1
        && await f.ContarAsync(sqlExacta, ("@o", objetivoRenovar), ("@u", f.AdministradorId), ("@a", "renovar_abonos")) == 1,
        "audit: a successful renewal writes exactly one audit row (renovar_abonos, administrator actor, target)");

    var objetivoSuspender = $"objetivo-{Guid.NewGuid():N}";
    Verificar(await f.Repositorio(r => r.EstablecerSuspensionAsync(nueva.Asignacion.Id, true, f.AdministradorPublico, objetivoSuspender, DateTime.UtcNow))
        && await f.ContarAsync(sqlFilas, ("@o", objetivoSuspender)) == 1
        && await f.ContarAsync(sqlExacta, ("@o", objetivoSuspender), ("@u", f.AdministradorId), ("@a", "suspender_abonos")) == 1,
        "audit: a successful suspension writes exactly one audit row (suspender_abonos, administrator actor, target)");

    var objetivoReactivar = $"objetivo-{Guid.NewGuid():N}";
    Verificar(await f.Repositorio(r => r.EstablecerSuspensionAsync(nueva.Asignacion.Id, false, f.AdministradorPublico, objetivoReactivar, DateTime.UtcNow))
        && await f.ContarAsync(sqlFilas, ("@o", objetivoReactivar)) == 1
        && await f.ContarAsync(sqlExacta, ("@o", objetivoReactivar), ("@u", f.AdministradorId), ("@a", "reactivar_abonos")) == 1,
        "audit: a successful reactivation writes exactly one audit row (reactivar_abonos, administrator actor, target)");

    // (b) Operación que no cambia nada: no deja fila de auditoría.
    var objetivoIdempotente = $"objetivo-{Guid.NewGuid():N}";
    Verificar(await f.Repositorio(r => r.EstablecerSuspensionAsync(nueva.Asignacion.Id, false, f.AdministradorPublico, objetivoIdempotente, DateTime.UtcNow))
        && await f.ContarAsync(sqlFilas, ("@o", objetivoIdempotente)) == 0,
        "audit: reactivating a set that is already active changes nothing and writes no audit row");
    var objetivoDesconocido = $"objetivo-{Guid.NewGuid():N}";
    Verificar(!await f.Repositorio(r => r.EstablecerSuspensionAsync(Guid.NewGuid().ToString("D"), true, f.AdministradorPublico, objetivoDesconocido, DateTime.UtcNow))
        && await f.ContarAsync(sqlFilas, ("@o", objetivoDesconocido)) == 0,
        "audit: suspending an unknown set changes nothing and writes no audit row");
    var objetivoYaReemplazado = $"objetivo-{Guid.NewGuid():N}";
    var otra = FabricaAbonos.Construir(pasajero.Id, f.Pares, f.Mes, 20, 3, DateTime.UtcNow);
    Verificar(await f.Repositorio(r => r.ReemplazarAsync(asignacion.Id, otra.Asignacion, otra.Abonos, DateTime.UtcNow, f.AdministradorPublico, objetivoYaReemplazado)) == ResultadoReemplazo.YaReemplazado
        && await f.ContarAsync(sqlFilas, ("@o", objetivoYaReemplazado)) == 0,
        "audit: renewing an already replaced set is refused and writes no audit row");
    var objetivoDuplicado = $"objetivo-{Guid.NewGuid():N}";
    var duplicada = FabricaAbonos.Construir(pasajero.Id, f.Pares, f.Mes, 20, 4, DateTime.UtcNow);
    Verificar(!await f.Repositorio(r => r.CrearAsync(duplicada.Asignacion, duplicada.Abonos, f.AdministradorPublico, objetivoDuplicado, DateTime.UtcNow))
        && await f.ContarAsync(sqlFilas, ("@o", objetivoDuplicado)) == 0,
        "audit: a duplicate assignment is rejected and writes no audit row (the audit is rolled back with it)");

    // (c) Actor inexistente: se lanza la excepción y no queda ningún cambio de abonos ni auditoría.
    var actorAusente = $"actor-inexistente-{Guid.NewGuid():N}";
    var objetivoSinActor = $"objetivo-{Guid.NewGuid():N}";
    var pasajeroSinActor = await f.NuevoPasajeroAsync();
    var sinActor = FabricaAbonos.Construir(pasajeroSinActor.Id, f.Pares, f.Mes, 20, 1, DateTime.UtcNow);
    var errorAsignar = await Capturar(() => f.Repositorio(r => r.CrearAsync(sinActor.Asignacion, sinActor.Abonos, actorAusente, objetivoSinActor, DateTime.UtcNow)));
    Verificar(errorAsignar is UnauthorizedAccessException
        && await f.ContarAsync("SELECT COUNT(*) FROM asignacion_abonos WHERE pasajero_id = @p", ("@p", pasajeroSinActor.Id)) == 0
        && await f.ContarAsync("SELECT COUNT(*) FROM abono WHERE asignacion_id = @a", ("@a", sinActor.Asignacion.Id)) == 0
        && await f.ContarAsync(sqlFilas, ("@o", objetivoSinActor)) == 0,
        "audit: assigning with a missing actor throws UnauthorizedAccessException and stores neither the set, its abonos nor an audit row");

    var vigente = await f.SembrarAsync(await f.NuevoPasajeroAsync(), f.Mes, 20);
    var reemplazoSinActor = FabricaAbonos.Construir(vigente.Asignacion.PasajeroId, f.Pares, f.Mes, 30, 2, DateTime.UtcNow);
    var errorRenovar = await Capturar(() => f.Repositorio(r => r.ReemplazarAsync(vigente.Asignacion.Id, reemplazoSinActor.Asignacion, reemplazoSinActor.Abonos, DateTime.UtcNow, actorAusente, objetivoSinActor)));
    Verificar(errorRenovar is UnauthorizedAccessException
        && await f.ContarAsync("SELECT COUNT(*) FROM asignacion_abonos WHERE asignacion_id = @a AND vigente = 1 AND reemplazada_utc IS NULL", ("@a", vigente.Asignacion.Id)) == 1
        && await f.ContarAsync("SELECT COUNT(*) FROM asignacion_abonos WHERE pasajero_id = @p", ("@p", vigente.Asignacion.PasajeroId)) == 1
        && await f.ContarAsync(sqlFilas, ("@o", objetivoSinActor)) == 0,
        "audit: renewing with a missing actor throws and rolls back: the old set stays vigente, no new set, no audit row");

    var errorSuspender = await Capturar(() => f.Repositorio(r => r.EstablecerSuspensionAsync(vigente.Asignacion.Id, true, actorAusente, objetivoSinActor, DateTime.UtcNow)));
    Verificar(errorSuspender is UnauthorizedAccessException
        && await f.ContarAsync("SELECT COUNT(*) FROM asignacion_abonos WHERE asignacion_id = @a AND suspendida = 0", ("@a", vigente.Asignacion.Id)) == 1
        && await f.ContarAsync(sqlFilas, ("@o", objetivoSinActor)) == 0,
        "audit: suspending with a missing actor throws and rolls back: the set is not suspended and no audit row exists");
}

static bool EsMySql(Exception? error, int numero)
{
    for (var e = error; e is not null; e = e.InnerException)
        if (e is MySqlException m && m.Number == numero) return true;
    return false;
}

// 3819: ER_CHECK_CONSTRAINT_VIOLATED.
static bool EsCheckViolado(Exception? error) => EsMySql(error, 3819);

static async Task<Exception?> Capturar(Func<Task> accion)
{
    try { await accion(); return null; }
    catch (Exception e) { return e; }
}

// Lanza n tareas a la vez, cada una con su propia conexión, y devuelve todos los resultados.
static async Task<T[]> Simultaneos<T>(int n, Func<Task<T>> accion)
{
    var inicio = new TaskCompletionSource();
    var tareas = Enumerable.Range(0, n).Select(_ => Task.Run(async () => { await inicio.Task; return await accion(); })).ToArray();
    inicio.SetResult();
    return await Task.WhenAll(tareas);
}

static void Verificar(bool condicion, string afirmacion)
{
    if (!condicion) throw new HarnessFailure(afirmacion);
    Console.WriteLine($"PASS: {afirmacion}");
}

sealed record PasajeroPrueba(string Id, string Publico, string Correo);

sealed record ConjuntoSembrado(AsignacionAbonos Asignacion, List<Abono> Abonos);

sealed class Fixture
{
    public required string Conexion { get; init; }
    public required string Password { get; init; }
    public required TimeZoneInfo Zona { get; init; }
    public required DateTime Mes { get; init; }
    public required string P1 { get; init; }
    public required string P2 { get; init; }
    public required string P3 { get; init; }
    public required string ServicioP1P2 { get; init; }
    public required string ServicioP2P1 { get; init; }
    public required string ServicioP2P3 { get; init; }
    public required string CobradorPublico { get; init; }
    public required string CobradorSinAsignarPublico { get; init; }
    public required string CobradorCorreo { get; init; }
    public required string CobradorId { get; init; }
    // Actor de las operaciones administrativas sobre abonos (asignar, renovar, suspender, reactivar): rol Administrador.
    public required string AdministradorPublico { get; init; }
    public required string AdministradorId { get; init; }
    // Segundo cobrador asignado a los mismos servicios (para la clave de idempotencia de otro cobrador).
    public required string Cobrador2Publico { get; init; }
    public IReadOnlyList<(string ExtremoA, string ExtremoB)> Pares => [(P1, P2), (P2, P3)];

    public static async Task<Fixture> CrearAsync(string conexion, string password, TimeZoneInfo zona, DateTime mes)
    {
        var sufijo = Guid.NewGuid().ToString("N")[..12];
        await using var contexto = Crear(conexion);
        var paradas = new[] { "Abonos A " + sufijo, "Abonos B " + sufijo, "Abonos C " + sufijo }.Select(n => new Parada { Nombre = n }).ToArray();
        contexto.Paradas.AddRange(paradas);
        var tramos = new[]
        {
            new Tramo { OrigenId = paradas[0].Id, DestinoId = paradas[1].Id },
            new Tramo { OrigenId = paradas[1].Id, DestinoId = paradas[0].Id },
            new Tramo { OrigenId = paradas[1].Id, DestinoId = paradas[2].Id }
        };
        contexto.Tramos.AddRange(tramos);
        await contexto.SaveChangesAsync();
        var salida = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zona).Date.AddHours(23);
        var servicios = tramos.Select(t => new Servicio
        {
            TramoId = t.Id, Salida = salida, Llegada = salida.AddHours(1), Capacidad = 10, PoliticaAsiento = PoliticaAsiento.SinAsiento
        }).ToArray();
        contexto.Servicios.AddRange(servicios);
        await contexto.SaveChangesAsync();

        var contadores = new ContadoresRepository(contexto, new Correlativo());
        var cuentas = new CuentasRepository(contexto, contadores, new PasswordHasher<Usuario>());
        var rolCobrador = await contexto.Roles.FirstOrDefaultAsync(r => r.Nombre == nameof(RolIngreso.Cobrador)) ?? await cuentas.CrearRolAsync(RolIngreso.Cobrador);
        var cobradorCorreo = $"cobrador.abonos.{sufijo}@example.test";
        var cobrador = await cuentas.CrearUsuarioAsync("Prueba", cobradorCorreo, password, rolCobrador.Identificador);
        var sinAsignar = await cuentas.CrearUsuarioAsync("Prueba", $"cobrador.abonos.sin.{sufijo}@example.test", password, rolCobrador.Identificador);
        var cobrador2 = await cuentas.CrearUsuarioAsync("Prueba", $"cobrador.abonos.dos.{sufijo}@example.test", password, rolCobrador.Identificador);
        var rolAdministrador = await contexto.Roles.FirstOrDefaultAsync(r => r.Nombre == nameof(RolIngreso.Administrador)) ?? await cuentas.CrearRolAsync(RolIngreso.Administrador);
        var administrador = await cuentas.CrearUsuarioAsync("Prueba", $"administrador.abonos.{sufijo}@example.test", password, rolAdministrador.Identificador);
        contexto.AsignacionesCobrador.AddRange(servicios.Select(s => new AsignacionCobrador { UsuarioId = cobrador.Identificador, ServicioId = s.Id }));
        contexto.AsignacionesCobrador.AddRange(servicios.Select(s => new AsignacionCobrador { UsuarioId = cobrador2.Identificador, ServicioId = s.Id }));
        await contexto.SaveChangesAsync();
        return new Fixture
        {
            Conexion = conexion, Password = password, Zona = zona, Mes = mes,
            P1 = paradas[0].Id, P2 = paradas[1].Id, P3 = paradas[2].Id,
            ServicioP1P2 = servicios[0].Id, ServicioP2P1 = servicios[1].Id, ServicioP2P3 = servicios[2].Id,
            CobradorPublico = cobrador.IdentificadorPublico, CobradorSinAsignarPublico = sinAsignar.IdentificadorPublico, CobradorCorreo = cobradorCorreo,
            CobradorId = cobrador.Identificador, AdministradorPublico = administrador.IdentificadorPublico, AdministradorId = administrador.Identificador, Cobrador2Publico = cobrador2.IdentificadorPublico
        };
    }

    public async Task<PasajeroPrueba> NuevoPasajeroAsync()
    {
        await using var contexto = Crear(Conexion);
        var cuentas = new CuentasRepository(contexto, new ContadoresRepository(contexto, new Correlativo()), new PasswordHasher<Usuario>());
        var rol = await contexto.Roles.FirstOrDefaultAsync(r => r.Nombre == nameof(RolIngreso.Pasajero)) ?? await cuentas.CrearRolAsync(RolIngreso.Pasajero);
        var correo = $"pasajero.abonos.{Guid.NewGuid():N}@example.test";
        var usuario = await cuentas.CrearUsuarioAsync("Prueba", correo, Password, rol.Identificador);
        return new PasajeroPrueba(usuario.Identificador, usuario.IdentificadorPublico, correo);
    }

    public Task<ConjuntoSembrado> SembrarAsync(PasajeroPrueba pasajero, DateTime mes, int unidades) => SembrarEnAsync(pasajero.Id, mes, unidades);

    public async Task<ConjuntoSembrado> SembrarEnAsync(string pasajeroId, DateTime mes, int unidades)
    {
        var (asignacion, abonos) = FabricaAbonos.Construir(pasajeroId, Pares, mes, unidades, 1, DateTime.UtcNow);
        if (!await Repositorio(r => r.CrearAsync(asignacion, abonos, AdministradorPublico, "objetivo-publico-prueba", DateTime.UtcNow))) throw new HarnessFailure("seeding an abono set was rejected as a duplicate");
        return new ConjuntoSembrado(asignacion, abonos);
    }

    public async Task<T> Repositorio<T>(Func<AbonosRepository, Task<T>> accion)
    {
        await using var contexto = Crear(Conexion);
        return await accion(new AbonosRepository(contexto));
    }

    // Cada escaneo usa su propio DbContext (su propia conexión y transacción), como una solicitud HTTP real.
    public async Task<ResultadoValidacionTicketDto> EscanearAsync(string qr, string servicioId, string? cobradorPublico = null, string? idValidacion = null)
    {
        await using var contexto = Crear(Conexion);
        var servicio = new TicketsService(new TicketsRepository(contexto), TimeProvider.System, new ParametrosUbicacion { ZonaHoraria = Zona },
            new AbonosValidacionRepository(contexto), new ValidacionesProcesadasRepository(contexto));
        return await servicio.ValidarAsync(cobradorPublico ?? CobradorPublico,
            new ValidarTicketRequestDto { QrOpaco = qr, ServicioId = servicioId, IdValidacion = idValidacion });
    }

    public async Task<ValidacionProcesada> EjecutarIdempotenteAsync(string idValidacion, Func<CancellationToken, Task<string>> procesar)
    {
        await using var contexto = Crear(Conexion);
        return await new ValidacionesProcesadasRepository(contexto).EjecutarAsync(idValidacion, CobradorId, DateTime.UtcNow, procesar);
    }

    public async Task<(int Saldo, int Iniciales)> LeerAbonoAsync(string qr)
    {
        await using var contexto = Crear(Conexion);
        var fila = await contexto.Abonos.AsNoTracking().Where(a => a.QrOpaco == qr).Select(a => new { a.Saldo, a.Iniciales }).SingleAsync();
        return (fila.Saldo, fila.Iniciales);
    }

    public async Task<(DateTime? UsadoUtc, string? ValidadoPor)> LeerTicketAsync(string qr)
    {
        await using var contexto = Crear(Conexion);
        var fila = await contexto.Set<Ticket>().AsNoTracking().Where(t => t.QrOpaco == qr).Select(t => new { t.UsadoUtc, t.ValidadoPorUsuarioId }).SingleAsync();
        return (fila.UsadoUtc, fila.ValidadoPorUsuarioId);
    }

    // Siembra intento → tramo → pago aprobado → compra → compra_servicio → ticket (un tramo, del servicio indicado, hoy en Uruguay).
    public async Task<string> SembrarTicketAsync(PasajeroPrueba pasajero, string servicioId)
    {
        await using var contexto = Crear(Conexion);
        var contadores = new ContadoresRepository(contexto, new Correlativo());
        var ahora = DateTime.UtcNow;
        ahora = new DateTime(ahora.Ticks - ahora.Ticks % 10, DateTimeKind.Utc);
        var salida = TimeZoneInfo.ConvertTimeFromUtc(ahora, Zona).Date.AddHours(23);
        await using var transaccion = await contexto.Database.BeginTransactionAsync();
        var intentoId = await contadores.IncrementarAsync("IC-");
        var pagoId = await contadores.IncrementarAsync("PG-");
        var compraId = await contadores.IncrementarAsync("CO-");
        var csId = await contadores.IncrementarAsync("CS-");
        var ticketId = await contadores.IncrementarAsync("TI-");
        contexto.IntentosCompra.Add(new IntentoCompra { Id = intentoId, UsuarioId = pasajero.Id, CreadoUtc = ahora.AddMinutes(-5), HoldVenceUtc = ahora.AddMinutes(10) });
        contexto.TramosIntentoCompra.Add(new TramoIntentoCompra
        {
            IntentoId = intentoId, Orden = 1, ServicioId = servicioId, TramoId = "tramo-1", OrigenId = P1, OrigenNombre = "Abonos A",
            DestinoId = P2, DestinoNombre = "Abonos B", Salida = salida, Llegada = salida.AddHours(1), Importe = 100m, PoliticaAsiento = PoliticaAsiento.SinAsiento
        });
        contexto.Set<Pago>().Add(new Pago
        {
            Id = pagoId, IntentoId = intentoId, ImporteEsperado = 100m, ImportePagado = 100m, Moneda = "UYU", Estado = EstadoPago.Aprobado,
            ClaveCreacion = Guid.NewGuid(), OrdenProveedorId = $"TEST-{Guid.NewGuid():N}", CreadoUtc = ahora.AddMinutes(-4), ActualizadoUtc = ahora.AddMinutes(-3)
        });
        contexto.Set<TramoPago>().Add(new TramoPago { PagoId = pagoId, IntentoId = intentoId, Orden = 1, Importe = 100m });
        contexto.Set<Compra>().Add(new Compra { Id = compraId, IntentoId = intentoId, PagoId = pagoId, ImporteTotal = 100m, ConfirmadoUtc = ahora.AddMinutes(-2) });
        contexto.Set<CompraServicio>().Add(new CompraServicio { Id = csId, CompraId = compraId, IntentoId = intentoId, PagoId = pagoId, Orden = 1, Importe = 100m });
        var qr = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        contexto.Set<Ticket>().Add(new Ticket { Id = ticketId, CompraServicioId = csId, QrOpaco = qr, EmitidoUtc = ahora.AddMinutes(-2) });
        await contexto.SaveChangesAsync();
        await transaccion.CommitAsync();
        return qr;
    }

    public async Task<long> ContarAsync(string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var contexto = Crear(Conexion);
        await contexto.Database.OpenConnectionAsync();
        await using var comando = contexto.Database.GetDbConnection().CreateCommand();
        comando.CommandText = sql;
        foreach (var (nombre, valor) in parametros)
        {
            var p = comando.CreateParameter();
            p.ParameterName = nombre;
            p.Value = valor;
            comando.Parameters.Add(p);
        }
        return Convert.ToInt64(await comando.ExecuteScalarAsync());
    }

    // SQL propio de la prueba, con valores que genera ella misma (GUID, hexadecimales, enteros): nunca entrada externa.
    public async Task EjecutarAsync(string sql)
    {
        await using var contexto = Crear(Conexion);
        await contexto.Database.ExecuteSqlRawAsync(sql);
    }

    public string InsertarAbono(string asignacionId, int orden, int iniciales, int saldo) =>
        $"INSERT INTO abono (abono_id, asignacion_id, orden, extremo_a_id, extremo_b_id, iniciales, saldo, qr_opaco) VALUES ('{Guid.NewGuid():D}', '{asignacionId}', {orden}, '{P1}', '{P3}', {iniciales}, {saldo}, '{Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32))}')";

    private static BerrutiDbContext Crear(string conexion) =>
        new(new DbContextOptionsBuilder<BerrutiDbContext>().UseMySQL(conexion).AddInterceptors(new EsperaBloqueoInterceptor()).Options);
}

sealed class HarnessFailure(string message) : Exception(message);
