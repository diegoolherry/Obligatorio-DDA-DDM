using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using API_Berruti.Data;
using API_Berruti.DTOs.Authentication;
using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Authentication;
using API_Berruti.Models.Location;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Repositories.Operational;
using API_Berruti.Security.Authentication;
using API_Berruti.Services.Correos;
using API_Berruti.Services.Identifiers;
using API_Berruti.Services.Location;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;

// FIN-045-02: venta en efectivo en el mostrador, comprobada por HTTP contra el API real (proceso aparte, Production detrás
// de un proxy simulado) y MySQL real. La confirmación web se hace con el repositorio real y una orden simulada (no hay
// Mercado Pago). Usa SOLO la base de prueba dedicada de compras. Sin los flags no lee variables ni abre conexiones.
const string Uso = "--migrate --allow-test-db-writes (base de prueba vacía) | --run --allow-test-db-writes (base migrada). "
    + "Variables: BERUTI_MYSQL_PURCHASE_TEST_CONNECTION, DemoSeed__Contrasena.";

if (args.Length == 0 || args.SequenceEqual(["--plan"]))
{
    Console.WriteLine("PLANNED ONLY: no environment read, no connection, no process started.");
    Console.WriteLine(Uso);
    return 0;
}
var migrar = args.SequenceEqual(["--migrate", "--allow-test-db-writes"]);
if (!migrar && !args.SequenceEqual(["--run", "--allow-test-db-writes"]))
{
    Console.Error.WriteLine("REFUSED. " + Uso);
    return 2;
}

var conexion = ConfiguracionAutenticacion.ValidarConexion(
    Environment.GetEnvironmentVariable("BERUTI_MYSQL_PURCHASE_TEST_CONNECTION"), "PurchaseTests").ConnectionString;
var contrasena = Environment.GetEnvironmentVariable("DemoSeed__Contrasena")
    ?? throw new InvalidOperationException("Falta DemoSeed__Contrasena.");
var fallos = 0;
var pruebas = 0;
void Comprobar(string nombre, bool condicion, string? detalle = null)
{
    pruebas++;
    if (condicion) Console.WriteLine("PASS: " + nombre);
    else { fallos++; Console.WriteLine($"FAIL: {nombre}{(detalle is null ? "" : " [" + detalle + "]")}"); }
}

BerrutiDbContext Contexto() => new(new DbContextOptionsBuilder<BerrutiDbContext>().UseMySQL(conexion).Options);
async Task<long> Escalar(string sql)
{
    await using var db = Contexto();
    await db.Database.OpenConnectionAsync();
    await using var comando = db.Database.GetDbConnection().CreateCommand();
    comando.CommandText = sql;
    return Convert.ToInt64(await comando.ExecuteScalarAsync() ?? 0);
}
async Task<string> Texto(string sql)
{
    await using var db = Contexto();
    await db.Database.OpenConnectionAsync();
    await using var comando = db.Database.GetDbConnection().CreateCommand();
    comando.CommandText = sql;
    await using var lector = await comando.ExecuteReaderAsync();
    var salida = new StringBuilder();
    while (await lector.ReadAsync())
    {
        for (var i = 0; i < lector.FieldCount; i++) salida.Append(lector.IsDBNull(i) ? "NULL" : Convert.ToString(lector.GetValue(i), System.Globalization.CultureInfo.InvariantCulture)).Append('|');
        salida.Append('\n');
    }
    return salida.ToString();
}
async Task<int> Sql(string sql)
{
    await using var db = Contexto();
    return await db.Database.ExecuteSqlRawAsync(sql);
}
async Task<Exception?> Capturar(Func<Task> accion)
{
    try { await accion(); return null; }
    catch (Exception e) { return e; }
}

if (migrar) { await MigracionAsync(); await MigracionIndicesAsync(); } else await RecorridoAsync();
Console.WriteLine($"{pruebas - fallos}/{pruebas} PASS, {fallos} FAIL.");
return fallos == 0 ? 0 : 1;

// La migración corre sola contra la base desplegada: se aplica sobre una base con compras web guardadas.
async Task MigracionAsync()
{
    const string Anterior = "20261226195641_VendedoresAgencias";
    if (await Escalar("SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE()") != 0)
        throw new InvalidOperationException("--migrate requiere una base de prueba vacía; no se limpia nada.");
    await using (var db = Contexto()) await db.GetService<IMigrator>().MigrateAsync(Anterior);
    await Sql("INSERT INTO usuario (usuario_id, identificador_publico, nombre, correo, contrasena, activo, version_credencial) VALUES "
        + "('US-1', 'publico-uno', 'Uno', 'uno@example.test', 'hash-uno', 1, 0)");
    await Sql("INSERT INTO intento_compra (intento_id, usuario_id, creado_utc, hold_vence_utc) VALUES ('IC-1', 'US-1', '2026-12-01 00:00:00', '2026-12-01 00:10:00')");
    await Sql("INSERT INTO pago (pago_id, intento_id, importe_esperado, importe_pagado, moneda, estado, clave_creacion, orden_proveedor_id, creado_utc, actualizado_utc) VALUES "
        + "('PG-1', 'IC-1', 100, 100, 'UYU', 'Aprobado', '11111111-1111-1111-1111-111111111111', 'orden-1', '2026-12-01 00:01:00', '2026-12-01 00:02:00')");
    // Los contadores quedan después de las filas sembradas con id fijo: --run sigue sobre esta misma base.
    await Sql("INSERT INTO contador_entidad (prefijo, ultimo) VALUES ('US-', 1), ('IC-', 2), ('PG-', 1) "
        + "ON DUPLICATE KEY UPDATE ultimo = GREATEST(ultimo, VALUES(ultimo))");
    const string Intentos = "SELECT intento_id, usuario_id, creado_utc, hold_vence_utc, clave_creacion FROM intento_compra ORDER BY intento_id";
    const string Pagos = "SELECT * FROM pago ORDER BY pago_id";
    var antes = (await Texto(Intentos), await Texto(Pagos));

    var error = await Capturar(async () => { await using var db = Contexto(); await db.Database.MigrateAsync(); });
    Comprobar("las migraciones pendientes se aplican sobre una base con compras web", error is null, error?.GetType().Name + " " + error?.Message);
    Comprobar("el intento y el pago web quedan idénticos", antes == (await Texto(Intentos), await Texto(Pagos)));
    var canal = "";
    await Capturar(async () => canal = await Texto("SELECT canal FROM intento_compra"));
    Comprobar("el intento existente queda con canal Web", canal == "Web|\n", canal);
    Comprobar("existe la tabla venta_mostrador",
        await Escalar("SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'venta_mostrador'") == 1);

    // La versión anterior del API (sin canal) puede seguir insertando mientras se despliega la nueva.
    var anterior = await Capturar(() => Sql("INSERT INTO intento_compra (intento_id, usuario_id, creado_utc, hold_vence_utc) VALUES ('IC-2', 'US-1', '2026-12-01 00:00:00', '2026-12-01 00:10:00')"));
    Comprobar("un alta web sin indicar canal sigue funcionando", anterior is null, anterior?.Message);
    foreach (var (caso, columnas, valores) in new[]
    {
        ("una compra web sin usuario", "usuario_id", "NULL"),
        ("una compra web explícita sin usuario", "usuario_id, canal", "NULL, 'Web'"),
        ("una venta de mostrador con usuario comprador", "usuario_id, canal", "'US-1', 'Mostrador'"),
        ("un canal desconocido", "usuario_id, canal", "'US-1', 'Otro'"),
    })
    {
        var rechazo = await Capturar(() => Sql($"INSERT INTO intento_compra (intento_id, {columnas}, creado_utc, hold_vence_utc) VALUES ('IC-9', {valores}, '2026-12-01 00:00:00', '2026-12-01 00:10:00')"));
        Comprobar($"la base rechaza {caso}", rechazo is not null && await Escalar("SELECT COUNT(*) FROM intento_compra WHERE intento_id = 'IC-9'") == 0);
    }

    // Down con una venta de mostrador: se detiene sin borrar nada.
    await Capturar(() => Sql("INSERT INTO intento_compra (intento_id, usuario_id, canal, creado_utc, hold_vence_utc) VALUES ('IC-3', NULL, 'Mostrador', '2026-12-01 00:00:00', '2026-12-01 00:10:00')"));
    var reversa = await Capturar(async () => { await using var db = Contexto(); await db.GetService<IMigrator>().MigrateAsync(Anterior); });
    Comprobar("revertir la migración con ventas de mostrador falla sin borrar ventas",
        reversa is not null && await Escalar("SELECT COUNT(*) FROM intento_compra WHERE intento_id = 'IC-3'") == 1
        && await Escalar("SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'venta_mostrador'") == 1);
    await Capturar(() => Sql("DELETE FROM intento_compra WHERE intento_id = 'IC-3'"));
    var limpia = await Capturar(async () => { await using var db = Contexto(); await db.GetService<IMigrator>().MigrateAsync(Anterior); });
    var repetida = await Capturar(async () => { await using var db = Contexto(); await db.Database.MigrateAsync(); });
    Comprobar("sin ventas de mostrador la migración se revierte y se vuelve a aplicar", limpia is null && repetida is null, limpia?.Message ?? repetida?.Message);
    var clavesForaneas = await Escalar("SELECT COUNT(*) FROM information_schema.referential_constraints WHERE constraint_schema = DATABASE() AND constraint_name = 'fk_intento_compra_usuario'");
    Comprobar("tras revertir y aplicar siguen la clave foránea del usuario y las filas web",
        clavesForaneas == 1 && await Texto("SELECT intento_id, canal FROM intento_compra ORDER BY intento_id") == "IC-1|Web|\nIC-2|Web|\n");
}

// FIN-047: la migración de índices sobre una base poblada con el esquema anterior (4d5a2ff), incluso con filas huérfanas.
async Task MigracionIndicesAsync()
{
    const string Anterior = "20261226214345_VentaMostrador";
    const string Indices = "SELECT TABLE_NAME, INDEX_NAME, NON_UNIQUE, GROUP_CONCAT(COLUMN_NAME ORDER BY SEQ_IN_INDEX) FROM information_schema.STATISTICS "
        + "WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME IN ('intento_compra', 'asignacion_abonos') GROUP BY TABLE_NAME, INDEX_NAME, NON_UNIQUE ORDER BY 1, 2";
    const string Filas = "SELECT intento_id, usuario_id, canal, clave_creacion, creado_utc, hold_vence_utc FROM intento_compra ORDER BY intento_id";
    const string Abonos = "SELECT * FROM asignacion_abonos ORDER BY asignacion_id";
    async Task<string> Contenido() => await Texto(Filas) + await Texto(Abonos);
    async Task MigrarA(string? destino)
    {
        await using var db = Contexto();
        if (destino is null) await db.Database.MigrateAsync();
        else await db.GetService<IMigrator>().MigrateAsync(destino);
    }

    await MigrarA(Anterior);
    var anteriores = await Texto(Indices);
    await Sql("INSERT INTO parada (parada_id, nombre) VALUES ('migra-a', 'Migración A'), ('migra-b', 'Migración B')");
    await Sql(Asignacion("migra-1", "US-1", "1", "NULL") + ", " + Valores("migra-2", "US-1", "NULL", "UTC_TIMESTAMP(6)"));
    // Con el esquema anterior estas dos referencias a un usuario inexistente se aceptaban: la migración tiene que pasar igual.
    var huerfanas = await Capturar(async () =>
    {
        await Sql("INSERT INTO intento_compra (intento_id, usuario_id, creado_utc, hold_vence_utc) VALUES ('IC-90', 'US-999', '2026-12-01 00:00:00', '2026-12-01 00:10:00')");
        await Sql(Asignacion("migra-3", "US-999", "NULL", "UTC_TIMESTAMP(6)"));
    });
    Console.WriteLine("INFO: filas huérfanas sembradas en el esquema anterior: " + (huerfanas is null ? "sí" : "no (" + huerfanas.Message + ")"));
    var antes = await Contenido();
    var error = await Capturar(() => MigrarA(null));
    Comprobar("FIN-047: la migración se aplica sobre una base poblada, con filas huérfanas, y no cambia filas",
        error is null && await Contenido() == antes, error?.Message);
    var nuevos = await Texto(Indices);
    Comprobar("FIN-047: los únicos cambian de orden y cada clave foránea tiene su índice",
        nuevos.Contains("intento_compra|uq_intento_compra_usuario_clave|0|clave_creacion,usuario_id|")
        && nuevos.Contains("intento_compra|IX_intento_compra_usuario_id|1|usuario_id|")
        && nuevos.Contains("asignacion_abonos|uq_asignacion_abonos_vigente|0|clave_itinerario,pasajero_id,vigente_desde,vigente|")
        && nuevos.Contains("asignacion_abonos|IX_asignacion_abonos_pasajero_id|1|pasajero_id|"), nuevos);
    var reversa = await Capturar(() => MigrarA(Anterior));
    Comprobar("FIN-047: Down restaura los índices anteriores sin cambiar filas",
        reversa is null && await Texto(Indices) == anteriores && await Contenido() == antes, reversa?.Message ?? await Texto(Indices));
    var repetida = await Capturar(() => MigrarA(null));
    Comprobar("FIN-047: Up se vuelve a aplicar", repetida is null && await Texto(Indices) == nuevos, repetida?.Message);

    // MySQL no revierte el DDL: un despliegue cortado deja cambios aplicados sin la fila del historial.
    const string PrimerAlter = "ALTER TABLE `intento_compra` DROP INDEX `uq_intento_compra_usuario_clave`, "
        + "ADD UNIQUE INDEX `uq_intento_compra_usuario_clave` (`clave_creacion`, `usuario_id`)";
    await MigrarA(Anterior);
    await Sql(PrimerAlter);
    var cortada = await Capturar(() => MigrarA(null));
    Comprobar("FIN-047: cortada entre los dos ALTER, la migración se vuelve a aplicar",
        cortada is null && await Texto(Indices) == nuevos, cortada?.Message);
    // Cortada después del segundo ALTER y antes del historial: falla hasta anotarla a mano (deploy-railway.md).
    await MigrarA(Anterior);
    await Sql(PrimerAlter);
    await Sql("ALTER TABLE `asignacion_abonos` ADD INDEX `IX_asignacion_abonos_pasajero_id` (`pasajero_id`), DROP INDEX `uq_asignacion_abonos_vigente`, "
        + "ADD UNIQUE INDEX `uq_asignacion_abonos_vigente` (`clave_itinerario`, `pasajero_id`, `vigente_desde`, `vigente`)");
    var duplicada = await Capturar(() => MigrarA(null));
    await Sql("INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`) VALUES ('20261226232715_IndicesClavesForaneas', '10.0.11')");
    var recuperada = await Capturar(() => MigrarA(null));
    Comprobar("FIN-047: cortada después del segundo ALTER, se recupera anotando la migración en el historial",
        duplicada?.Message.Contains("Duplicate key name 'IX_asignacion_abonos_pasajero_id'") == true && recuperada is null && await Texto(Indices) == nuevos,
        duplicada?.Message + " " + recuperada?.Message);
    await Sql("DELETE FROM intento_compra WHERE intento_id = 'IC-90'");
    await Sql("DELETE FROM asignacion_abonos WHERE asignacion_id LIKE 'migra-%'");

    static string Valores(string id, string pasajero, string vigente, string reemplazada) =>
        $"('{id}', '{pasajero}', 'migra-a', 'migra-b', 'migra-a>migra-b', '2026-12-01', '2026-12-31', 1, 0, {vigente}, UTC_TIMESTAMP(6), {reemplazada})";
    static string Asignacion(string id, string pasajero, string vigente, string reemplazada) =>
        "INSERT INTO asignacion_abonos (asignacion_id, pasajero_id, origen_id, destino_id, clave_itinerario, vigente_desde, vigente_hasta, generacion, suspendida, vigente, creado_utc, reemplazada_utc) VALUES "
        + Valores(id, pasajero, vigente, reemplazada);
}

async Task RecorridoAsync()
{
    await using (var db = Contexto())
        if ((await db.Database.GetPendingMigrationsAsync()).Any())
            throw new InvalidOperationException("Hay migraciones pendientes: prepará la base antes de --run.");
    var marca = Guid.NewGuid().ToString("N")[..10];
    foreach (var prefijo in new[] { "US-", "RO-", "SA-", "IC-", "PG-", "CO-", "CS-", "TI-" })
        if (await Escalar($"SELECT COUNT(*) FROM contador_entidad WHERE prefijo = '{prefijo}'") == 0)
            await Sql($"INSERT INTO contador_entidad (prefijo, ultimo) VALUES ('{prefijo}', 0)");

    var admin = await CrearCuentaAsync(RolIngreso.Administrador, "admin");
    var pasajero = await CrearCuentaAsync(RolIngreso.Pasajero, "pasajero");
    var cobrador = await CrearCuentaAsync(RolIngreso.Cobrador, "cobrador");
    var vendedor = await CrearCuentaAsync(RolIngreso.Vendedor, "vendedor");
    var colega = await CrearCuentaAsync(RolIngreso.Vendedor, "colega");
    var ajeno = await CrearCuentaAsync(RolIngreso.Vendedor, "ajeno");
    var suelto = await CrearCuentaAsync(RolIngreso.Vendedor, "suelto");
    var centro = "ag-centro-" + marca;
    var norte = "ag-norte-" + marca;
    await Sql($"INSERT INTO agencia (agencia_id, nombre) VALUES ('{centro}', 'Centro {marca}'), ('{norte}', 'Norte {marca}')");
    await Sql($"INSERT INTO vendedor_agencia (usuario_id, agencia_id) VALUES ('{vendedor.Id}', '{centro}'), ('{colega.Id}', '{centro}'), ('{ajeno.Id}', '{norte}')");

    using var api = await Api.IniciarAsync(conexion);
    var tAdmin = await api.IngresarAsync(admin.Correo, contrasena);
    var tPasajero = await api.IngresarAsync(pasajero.Correo, contrasena);
    var tCobrador = await api.IngresarAsync(cobrador.Correo, contrasena);
    var tVendedor = await api.IngresarAsync(vendedor.Correo, contrasena);
    var tColega = await api.IngresarAsync(colega.Correo, contrasena);
    var tAjeno = await api.IngresarAsync(ajeno.Correo, contrasena);
    var tSuelto = await api.IngresarAsync(suelto.Correo, contrasena);

    const string Ventas = "/api/mostrador/ventas";
    var uruguay = TimeZoneInfo.FindSystemTimeZoneById("America/Montevideo");
    var hoy = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, uruguay).Date;

    static string? Campo(string cuerpo, params string[] ruta)
    {
        try
        {
            var elemento = JsonDocument.Parse(cuerpo).RootElement;
            foreach (var nombre in ruta)
            {
                if (elemento.ValueKind == JsonValueKind.Array && int.TryParse(nombre, out var i) && i < elemento.GetArrayLength()) elemento = elemento[i];
                else if (elemento.ValueKind != JsonValueKind.Object || !elemento.TryGetProperty(nombre, out elemento)) return null;
            }
            return elemento.ValueKind == JsonValueKind.String ? elemento.GetString() : elemento.GetRawText();
        }
        catch (JsonException) { return null; }
    }
    static bool Monto(string? texto, decimal esperado) =>
        decimal.TryParse(texto, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var valor) && valor == esperado;

    static object Pedido(Guid claveVenta, decimal importe, string[] servicios, int?[]? asientos = null, string? nombre = null, string? contacto = null) => new
    {
        claveVenta,
        tramos = servicios.Select((s, i) => new { orden = i + 1, servicioId = s, numeroAsiento = asientos?[i] }).ToArray(),
        importeEsperado = importe,
        nombre,
        contacto
    };
    Task<(int Estado, string Cuerpo)> Vender(string? token, object cuerpo) => api.EnviarAsync(HttpMethod.Post, Ventas, token, cuerpo);
    Task<(int Estado, string Cuerpo)> Reservar(string token, string[] servicios) =>
        api.EnviarAsync(HttpMethod.Post, "/api/intentos-compra", token, new { tramos = servicios.Select((s, i) => new { orden = i + 1, servicioId = s }).ToArray() });

    // Todo lo que una venta rechazada no puede tocar, incluidos los contadores de identificadores.
    const string Conteos = "SELECT CONCAT('a ', (SELECT COUNT(*) FROM intento_compra), ' ', (SELECT COUNT(*) FROM tramo_intento_compra), ' ', "
        + "(SELECT COUNT(*) FROM hold_asiento), ' ', (SELECT COUNT(*) FROM pago), ' ', (SELECT COUNT(*) FROM tramo_pago), ' ', (SELECT COUNT(*) FROM compra), ' ', "
        + "(SELECT COUNT(*) FROM compra_servicio), ' ', (SELECT COUNT(*) FROM ticket), ' ', (SELECT COUNT(*) FROM auditoria_administrativa), ' ', "
        + "(SELECT COUNT(*) FROM correo_saliente)) UNION ALL SELECT CONCAT(prefijo, ultimo) FROM contador_entidad ORDER BY 1";
    async Task<string> Foto()
    {
        var ventas = "sin tabla";
        await Capturar(async () => ventas = (await Escalar("SELECT COUNT(*) FROM venta_mostrador")).ToString());
        return ventas + "\n" + await Texto(Conteos);
    }

    // ---------- 401 y 403 ----------
    var viaje = await CrearViajeAsync(hoy.AddDays(10), 4);
    var antes = await Foto();
    var pedido = Pedido(Guid.NewGuid(), 300m, [viaje.S13]);
    var anonimo = await Vender(null, pedido);
    Comprobar("401 sin sesión al vender", anonimo.Estado == 401 && anonimo.Cuerpo == "", $"{anonimo.Estado}");
    Comprobar("401 sin sesión al consultar una venta", (await api.EnviarAsync(HttpMethod.Get, Ventas + "/CO-1", null)).Estado == 401);
    foreach (var (nombre, token) in new[] { ("administrador", tAdmin), ("pasajero", tPasajero), ("cobrador", tCobrador) })
    {
        var r = await Vender(token, pedido);
        Comprobar($"403 {nombre} al vender, sin crear la venta", r.Estado == 403 && await Foto() == antes, $"{r.Estado} {r.Cuerpo}");
    }
    foreach (var (nombre, token) in new[] { ("pasajero", tPasajero), ("cobrador", tCobrador) })
    {
        var r = await api.EnviarAsync(HttpMethod.Get, Ventas + "/CO-1", token);
        Comprobar($"403 {nombre} al consultar una venta", r.Estado == 403, $"{r.Estado}");
    }
    var sinAgencia = await Vender(tSuelto, pedido);
    Comprobar("un vendedor sin agencia no vende",
        sinAgencia.Estado == 403 && Campo(sinAgencia.Cuerpo, "codigo") == "vendedorSinAgencia" && await Foto() == antes, $"{sinAgencia.Estado} {sinAgencia.Cuerpo}");
    await Sql($"UPDATE usuario SET activo = 0 WHERE usuario_id = '{vendedor.Id}'");
    var inactivo = await Vender(tVendedor, pedido);
    await Sql($"UPDATE usuario SET activo = 1 WHERE usuario_id = '{vendedor.Id}'");
    Comprobar("un vendedor desactivado no vende con su JWT vigente",
        inactivo.Estado == 403 && Campo(inactivo.Cuerpo, "codigo") == "vendedorNoAutorizado" && await Foto() == antes, $"{inactivo.Estado} {inactivo.Cuerpo}");

    // ---------- Venta ----------
    var correosAntes = await Escalar("SELECT COUNT(*) FROM correo_saliente");
    var clave = Guid.NewGuid();
    var conDatos = Pedido(clave, 300m, [viaje.S13], [2], "  Ana Pérez  ", " ana@example.test ");
    var venta = await Vender(tVendedor, conDatos);
    var ventaId = Campo(venta.Cuerpo, "ventaId") ?? "sin-venta";
    var qr = Campo(venta.Cuerpo, "tickets", "0", "qrOpaco") ?? "sin-qr";
    Comprobar("el vendedor vende en efectivo (201) con su agencia, el importe del servidor y un ticket con QR",
        venta.Estado == 201 && Campo(venta.Cuerpo, "agencia", "id") == centro && Campo(venta.Cuerpo, "agencia", "nombre") == $"Centro {marca}"
        && Monto(Campo(venta.Cuerpo, "importeTotal"), 300m) && Campo(venta.Cuerpo, "medioPago") == "efectivo" && Campo(venta.Cuerpo, "moneda") == "UYU"
        && Campo(venta.Cuerpo, "tickets", "0", "numeroAsiento") == "2" && Campo(venta.Cuerpo, "tickets", "0", "origenNombre") == viaje.Nombre1
        && Campo(venta.Cuerpo, "tickets", "0", "destinoNombre") == viaje.Nombre3 && Campo(venta.Cuerpo, "tickets", "0", "salida") is not null
        && System.Text.RegularExpressions.Regex.IsMatch(qr, "^[0-9A-F]{64}$"), $"{venta.Estado} {venta.Cuerpo}");
    Comprobar("la respuesta de la venta no repite nombre ni contacto",
        venta.Estado == 201 && !venta.Cuerpo.Contains("example.test") && !venta.Cuerpo.Contains("Ana P", StringComparison.Ordinal), venta.Cuerpo);
    var fila = "";
    await Capturar(async () => fila = await Texto("SELECT v.vendedor_id, v.agencia_id, v.medio_pago, v.nombre_pasajero, v.contacto_pasajero, c.importe_total, p.estado, p.importe_pagado, "
        + "p.orden_proveedor_id, p.checkout_url, i.usuario_id, i.canal FROM venta_mostrador v JOIN compra c ON c.compra_id = v.compra_id JOIN pago p ON p.pago_id = c.pago_id "
        + $"JOIN intento_compra i ON i.intento_id = c.intento_id WHERE v.compra_id = '{ventaId}'"));
    Comprobar("quedan vendedor, agencia, efectivo, importe y un pago aprobado sin orden ni comprador",
        fila == $"{vendedor.Id}|{centro}|Efectivo|Ana Pérez|ana@example.test|300.00|Aprobado|300.00|NULL|NULL|NULL|Mostrador|\n", fila);
    var intentoVenta = (await Texto($"SELECT intento_id FROM compra WHERE compra_id = '{ventaId}'")).TrimEnd('|', '\n');
    if (intentoVenta.Length == 0) intentoVenta = "sin-intento";
    Comprobar("la venta no crea holds ni correos, aunque se informó un correo como contacto",
        venta.Estado == 201 && await Escalar($"SELECT COUNT(*) FROM hold_asiento WHERE intento_id = '{intentoVenta}'") == 0 && await Escalar("SELECT COUNT(*) FROM correo_saliente") == correosAntes);
    var plano = await api.EnviarAsync(HttpMethod.Get, $"/api/servicios/{viaje.S12}/asientos", null);
    Comprobar("el plano público muestra ocupado el asiento vendido en el mostrador",
        plano.Estado == 200 && plano.Cuerpo.Contains("\"numero\":2,\"disponible\":false") && plano.Cuerpo.Contains("\"numero\":1,\"disponible\":true"), plano.Cuerpo);

    var sinDatos = await Vender(tVendedor, new { claveVenta = Guid.NewGuid(), tramos = new[] { new { orden = 1, servicioId = viaje.S12 } }, importeEsperado = 100 });
    Comprobar("la venta no exige nombre ni contacto y asigna asiento", sinDatos.Estado == 201 && Campo(sinDatos.Cuerpo, "tickets", "0", "numeroAsiento") == "1", $"{sinDatos.Estado} {sinDatos.Cuerpo}");
    var enBlanco = await Vender(tVendedor, Pedido(Guid.NewGuid(), 200m, [viaje.S23], null, "   ", ""));
    var enBlancoId = Campo(enBlanco.Cuerpo, "ventaId") ?? "sin";
    var datosBlanco = "";
    await Capturar(async () => datosBlanco = await Texto($"SELECT nombre_pasajero, contacto_pasajero FROM venta_mostrador WHERE compra_id = '{enBlancoId}'"));
    Comprobar("nombre y contacto en blanco se guardan vacíos", enBlanco.Estado == 201 && datosBlanco == "NULL|NULL|\n", $"{enBlanco.Estado}");
    var ajenos = await Vender(tVendedor, new
    {
        claveVenta = Guid.NewGuid(), tramos = new[] { new { orden = 1, servicioId = viaje.S13 } }, importeEsperado = 300,
        agenciaId = norte, vendedorId = ajeno.Id, usuarioId = pasajero.Id, precio = 1
    });
    var ajenosId = Campo(ajenos.Cuerpo, "ventaId") ?? "sin";
    var datosAjenos = "";
    await Capturar(async () => datosAjenos = await Texto($"SELECT vendedor_id, agencia_id FROM venta_mostrador WHERE compra_id = '{ajenosId}'"));
    Comprobar("agencia, vendedor y precio enviados por el cliente se ignoran",
        ajenos.Estado == 201 && datosAjenos == $"{vendedor.Id}|{centro}|\n", $"{ajenos.Estado}");

    // ---------- Consulta y reimpresión (D12) ----------
    foreach (var (nombre, token) in new[] { ("el vendedor", tVendedor), ("otro vendedor de la agencia", tColega), ("un administrador", tAdmin) })
    {
        var r = await api.EnviarAsync(HttpMethod.Get, $"{Ventas}/{ventaId}", token);
        Comprobar($"{nombre} consulta la venta con el mismo QR, nombre y contacto",
            r.Estado == 200 && Campo(r.Cuerpo, "tickets", "0", "qrOpaco") == qr && Campo(r.Cuerpo, "nombrePasajero") == "Ana Pérez"
            && Campo(r.Cuerpo, "contactoPasajero") == "ana@example.test" && Campo(r.Cuerpo, "agencia", "id") == centro, $"{r.Estado} {r.Cuerpo}");
    }
    var deOtra = await api.EnviarAsync(HttpMethod.Get, $"{Ventas}/{ventaId}", tAjeno);
    Comprobar("un vendedor de otra agencia no ve la venta (404, sin datos)",
        venta.Estado == 201 && deOtra.Estado == 404 && !deOtra.Cuerpo.Contains(qr) && !deOtra.Cuerpo.Contains("Ana"), $"{deOtra.Estado} {deOtra.Cuerpo}");
    var inexistente = await api.EnviarAsync(HttpMethod.Get, $"{Ventas}/CO-49999", tVendedor);
    var noAscii = await api.EnviarAsync(HttpMethod.Get, $"{Ventas}/ñ", tAdmin);
    Comprobar("una venta inexistente o un id no ASCII responden 404",
        venta.Estado == 201 && inexistente.Estado == 404 && noAscii.Estado == 404, $"{inexistente.Estado} {noAscii.Estado}");
    var sueltoConsulta = await api.EnviarAsync(HttpMethod.Get, $"{Ventas}/{ventaId}", tSuelto);
    Comprobar("un vendedor sin agencia no consulta ventas", sueltoConsulta.Estado == 403, $"{sueltoConsulta.Estado}");

    // ---------- Idempotencia ----------
    antes = await Foto();
    var repetida = await Vender(tVendedor, conDatos);
    Comprobar("repetir la clave devuelve la misma venta (200, mismo cuerpo) sin efectos",
        repetida.Estado == 200 && repetida.Cuerpo == venta.Cuerpo && await Foto() == antes, $"{repetida.Estado} {repetida.Cuerpo}");
    foreach (var (caso, otro) in new (string, object)[]
    {
        ("otro asiento", Pedido(clave, 300m, [viaje.S13], [3], "Ana Pérez", "ana@example.test")),
        ("otro servicio", Pedido(clave, 100m, [viaje.S12], [2], "Ana Pérez", "ana@example.test")),
        ("otro nombre", Pedido(clave, 300m, [viaje.S13], [2], "Otra", "ana@example.test")),
        ("sin contacto", Pedido(clave, 300m, [viaje.S13], [2], "Ana Pérez")),
        ("otro importe", Pedido(clave, 250m, [viaje.S13], [2], "Ana Pérez", "ana@example.test")),
    })
    {
        var r = await Vender(tVendedor, otro);
        Comprobar($"la misma clave con {caso} se rechaza (409 claveReutilizada)",
            r.Estado == 409 && Campo(r.Cuerpo, "codigo") == "claveReutilizada" && await Foto() == antes, $"{r.Estado} {r.Cuerpo}");
    }
    var deColega = await Vender(tColega, Pedido(clave, 300m, [viaje.S13]));
    Comprobar("la clave es por vendedor: la misma clave de otro vendedor es otra venta", deColega.Estado == 201 && Campo(deColega.Cuerpo, "ventaId") != ventaId, $"{deColega.Estado} {deColega.Cuerpo}");

    var paralelo = await CrearViajeAsync(hoy.AddDays(11), 4);
    var claveParalela = Guid.NewGuid();
    var rafaga = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Vender(tVendedor, Pedido(claveParalela, 300m, [paralelo.S13]))));
    Comprobar("ocho solicitudes simultáneas con la misma clave dejan una sola venta y un solo ticket",
        rafaga.Count(r => r.Estado == 201) == 1 && rafaga.Count(r => r.Estado == 200) == 7 && rafaga.Select(r => r.Cuerpo).Distinct().Count() == 1
        && await TicketsDe(paralelo) == 1, string.Join(",", rafaga.Select(r => r.Estado)));

    // ---------- Rechazos sin efectos ----------
    var chico = await CrearViajeAsync(hoy.AddDays(12), 1);
    var ultimoAsiento = await Vender(tVendedor, Pedido(Guid.NewGuid(), 300m, [chico.S13]));
    Comprobar("preparación: se vende el último asiento", ultimoAsiento.Estado == 201, $"{ultimoAsiento.Estado}");
    antes = await Foto();
    foreach (var (caso, cuerpo, estado, codigo) in new (string, object, int, string?)[]
    {
        ("sin asientos libres", Pedido(Guid.NewGuid(), 100m, [chico.S12]), 409, "asientoNoDisponible"),
        ("asiento elegido ocupado", Pedido(Guid.NewGuid(), 300m, [viaje.S13], [2]), 409, "asientoNoDisponible"),
        ("asiento que no existe", Pedido(Guid.NewGuid(), 300m, [viaje.S13], [99]), 409, "asientoNoDisponible"),
        ("un tramo libre y otro sin asiento: nada a medias", Pedido(Guid.NewGuid(), 250m, [chico.S23, chico.S34]), 409, "asientoNoDisponible"),
        ("importe menor que la tarifa", Pedido(Guid.NewGuid(), 1m, [viaje.S13]), 409, "importeCambiado"),
        ("servicio inexistente", Pedido(Guid.NewGuid(), 300m, ["no-existe"]), 404, null),
        ("secuencia que no se ofrece", Pedido(Guid.NewGuid(), 200m, [viaje.S23, viaje.S12]), 400, null),
        ("asiento en un vehículo sin numeración", Pedido(Guid.NewGuid(), 50m, [viaje.S34], [1]), 400, null),
        ("sin tramos", new { claveVenta = Guid.NewGuid(), tramos = Array.Empty<object>(), importeEsperado = 1 }, 400, null),
        ("tramo nulo", new { claveVenta = Guid.NewGuid(), tramos = new object?[] { null }, importeEsperado = 1 }, 400, null),
        ("sin clave", new { tramos = new[] { new { orden = 1, servicioId = viaje.S13 } }, importeEsperado = 300 }, 400, null),
        ("clave vacía", Pedido(Guid.Empty, 300m, [viaje.S13]), 400, null),
        ("sin importe esperado", new { claveVenta = Guid.NewGuid(), tramos = new[] { new { orden = 1, servicioId = viaje.S13 } } }, 400, null),
        ("nombre de 101 caracteres", Pedido(Guid.NewGuid(), 300m, [viaje.S13], null, new string('a', 101)), 400, null),
        ("contacto de 101 caracteres", Pedido(Guid.NewGuid(), 300m, [viaje.S13], null, null, new string('a', 101)), 400, null),
    })
    {
        var r = await Vender(tVendedor, cuerpo);
        Comprobar($"rechazo sin cambios: {caso}", r.Estado == estado && (codigo is null || Campo(r.Cuerpo, "codigo") == codigo) && await Foto() == antes, $"{r.Estado} {r.Cuerpo}");
    }
    var libre = await CrearViajeAsync(hoy.AddDays(18), 1);
    var alLimite = await Vender(tVendedor, Pedido(Guid.NewGuid(), 300m, [libre.S13], null, $"  {new string('n', 100)}  ", new string('c', 100)));
    Comprobar("nombre y contacto de 100 caracteres se aceptan", alLimite.Estado == 201, $"{alLimite.Estado} {alLimite.Cuerpo}");

    // ---------- Precio (D9) ----------
    var caro = await CrearViajeAsync(hoy.AddDays(13), 4);
    var claveVieja = Guid.NewGuid();
    var previa = await Vender(tVendedor, Pedido(claveVieja, 300m, [caro.S13]));
    await Sql($"UPDATE tarifa SET importe = 360 WHERE tramo_id = '{caro.Tramo13}'");
    antes = await Foto();
    var cambiado = await Vender(tVendedor, Pedido(Guid.NewGuid(), 300m, [caro.S13]));
    Comprobar("si cambió la tarifa se responde 409 importeCambiado con el importe nuevo, sin vender",
        previa.Estado == 201 && cambiado.Estado == 409 && Campo(cambiado.Cuerpo, "codigo") == "importeCambiado"
        && Monto(Campo(cambiado.Cuerpo, "importeActual"), 360m) && await Foto() == antes, $"{cambiado.Estado} {cambiado.Cuerpo}");
    var reintento = await Vender(tVendedor, Pedido(claveVieja, 300m, [caro.S13]));
    Comprobar("reintentar una venta ya hecha tras cambiar la tarifa devuelve la venta original", reintento.Estado == 200 && reintento.Cuerpo == previa.Cuerpo, $"{reintento.Estado} {reintento.Cuerpo}");
    var aceptado = await Vender(tVendedor, Pedido(Guid.NewGuid(), 360m, [caro.S13]));
    Comprobar("aceptando el importe nuevo se vende por ese importe", aceptado.Estado == 201 && Monto(Campo(aceptado.Cuerpo, "importeTotal"), 360m), $"{aceptado.Estado}");

    // ---------- Corte de venta (D8) ----------
    var ayer = await CrearViajeAsync(hoy.AddDays(-1), 4);
    var yaPartio = await CrearViajeAsync(hoy, 4, TimeSpan.Zero);
    antes = await Foto();
    foreach (var (caso, partido) in new[] { ("de ayer", ayer), ("de hoy cuya salida ya pasó", yaPartio) })
    {
        var r = await Vender(tVendedor, Pedido(Guid.NewGuid(), 300m, [partido.S13]));
        Comprobar($"no se vende un servicio {caso}", r.Estado == 409 && Campo(r.Cuerpo, "codigo") == "servicioYaSalio" && await Foto() == antes, $"{r.Estado} {r.Cuerpo}");
    }
    var porSalir = await CrearViajeAsync(hoy.AddDays(14), 4);
    var clavePorSalir = Guid.NewGuid();
    var antesDeSalir = await Vender(tVendedor, Pedido(clavePorSalir, 300m, [porSalir.S13]));
    await Sql($"UPDATE servicio SET salida = '{hoy:yyyy-MM-dd} 00:00:00' WHERE servicio_id = '{porSalir.S13}'");
    var despuesDeSalir = await Vender(tVendedor, Pedido(clavePorSalir, 300m, [porSalir.S13]));
    Comprobar("reintentar una venta hecha antes de la salida sigue devolviendo la venta",
        antesDeSalir.Estado == 201 && despuesDeSalir.Estado == 200 && despuesDeSalir.Cuerpo == antesDeSalir.Cuerpo, $"{despuesDeSalir.Estado} {despuesDeSalir.Cuerpo}");

    // ---------- Varios tramos y vehículo sin asientos numerados ----------
    var largo = await CrearViajeAsync(hoy.AddDays(15), 1);
    var dos = await Vender(tVendedor, Pedido(Guid.NewGuid(), 250m, [largo.S23, largo.S34]));
    Comprobar("una venta con transbordo emite un ticket con QR propio por tramo",
        dos.Estado == 201 && Campo(dos.Cuerpo, "tickets", "0", "orden") == "1" && Campo(dos.Cuerpo, "tickets", "1", "orden") == "2"
        && Campo(dos.Cuerpo, "tickets", "0", "qrOpaco") != Campo(dos.Cuerpo, "tickets", "1", "qrOpaco") && Campo(dos.Cuerpo, "tickets", "1", "numeroAsiento") == "null",
        $"{dos.Estado} {dos.Cuerpo}");
    var sinNumero = await Task.WhenAll(Vender(tVendedor, Pedido(Guid.NewGuid(), 50m, [largo.S34])), Vender(tColega, Pedido(Guid.NewGuid(), 50m, [largo.S34])));
    Comprobar("en un vehículo sin asientos numerados se vende como en la Web (sin cupo por asiento)", sinNumero.All(r => r.Estado == 201), string.Join(",", sinNumero.Select(r => r.Estado)));

    // ---------- El cobrador valida una sola vez ----------
    await using (var db = Contexto())
    {
        db.AsignacionesCobrador.Add(new AsignacionCobrador { UsuarioId = cobrador.Id, ServicioId = viaje.S13 });
        await db.SaveChangesAsync();
    }
    Task<(int Estado, string Cuerpo)> Validar() => api.EnviarAsync(HttpMethod.Post, "/api/validaciones-ticket", tCobrador, new { qrOpaco = qr, servicioId = viaje.S13 });
    var primera = await Validar();
    var segunda = await Validar();
    Comprobar("el cobrador valida el ticket de mostrador una sola vez",
        Campo(primera.Cuerpo, "resultado") == "valido" && Campo(segunda.Cuerpo, "resultado") == "yaUtilizado", $"{primera.Cuerpo} {segunda.Cuerpo}");
    Comprobar("la validación no muestra nombre ni contacto",
        venta.Estado == 201 && !(primera.Cuerpo + segunda.Cuerpo).Contains("Ana P") && !(primera.Cuerpo + segunda.Cuerpo).Contains("example.test"));

    // ---------- Ninguna cuenta la ve ni la opera por la Web ----------
    var compras = await api.EnviarAsync(HttpMethod.Get, "/api/compras", tPasajero);
    var tickets = await api.EnviarAsync(HttpMethod.Get, "/api/tickets", tPasajero);
    Comprobar("la venta no aparece en Mis compras ni en los tickets de un pasajero",
        venta.Estado == 201 && compras.Estado == 200 && tickets.Estado == 200 && !compras.Cuerpo.Contains(qr) && !compras.Cuerpo.Contains($"\"{ventaId}\"") && !tickets.Cuerpo.Contains(qr), $"{compras.Estado} {tickets.Estado}");
    async Task<string> FotoVenta() => await Foto()
        + await Texto($"SELECT estado, importe_pagado, actualizado_utc FROM pago WHERE intento_id = '{intentoVenta}'")
        + await Texto($"SELECT hold_vence_utc FROM intento_compra WHERE intento_id = '{intentoVenta}'");
    antes = await FotoVenta();
    foreach (var (metodo, ruta, cuerpo) in new (HttpMethod, string, object?)[]
    {
        (HttpMethod.Get, $"/api/intentos-compra/{intentoVenta}", null),
        (HttpMethod.Get, $"/api/intentos-compra/{intentoVenta}/cotizacion", null),
        (HttpMethod.Post, $"/api/intentos-compra/{intentoVenta}/pagos", new { huellaCotizacionAceptada = new string('A', 64) }),
        (HttpMethod.Get, $"/api/intentos-compra/{intentoVenta}/pagos/actual", null),
        (HttpMethod.Post, $"/api/intentos-compra/{intentoVenta}/pagos/sincronizar", null),
        (HttpMethod.Post, $"/api/intentos-compra/{intentoVenta}/cancelacion", null),
    })
    {
        var comoPasajero = await api.EnviarAsync(metodo, ruta, tPasajero, cuerpo);
        var comoVendedor = await api.EnviarAsync(metodo, ruta, tVendedor, cuerpo);
        Comprobar($"el pago en efectivo no se opera por {metodo} {ruta.Replace(intentoVenta, "{id}")}",
            venta.Estado == 201 && comoPasajero.Estado == 404 && comoVendedor.Estado == 403 && await FotoVenta() == antes, $"{comoPasajero.Estado}/{comoVendedor.Estado}");
    }
    var pendiente = await api.EnviarAsync(HttpMethod.Get, "/api/intentos-compra/pendiente", tPasajero);
    Comprobar("la venta no aparece como intento pendiente", venta.Estado == 201 && !pendiente.Cuerpo.Contains($"\"{intentoVenta}\""), $"{pendiente.Estado} {pendiente.Cuerpo}");

    // ---------- Reserva web vigente ----------
    var reservado = await CrearViajeAsync(hoy.AddDays(16), 1);
    var hold = await Reservar(tPasajero, [reservado.S13]);
    var intentoWeb = Campo(hold.Cuerpo, "intentoId") ?? "sin";
    antes = await Foto();
    var contraHold = await Vender(tVendedor, Pedido(Guid.NewGuid(), 100m, [reservado.S12]));
    Comprobar("el mostrador no vende un asiento con una reserva web vigente",
        hold.Estado == 201 && contraHold.Estado == 409 && Campo(contraHold.Cuerpo, "codigo") == "asientoNoDisponible" && await Foto() == antes, $"{hold.Estado} {contraHold.Estado}");
    var pagoWeb = await PrepararPagoAsync(intentoWeb);
    await Sql($"UPDATE intento_compra SET creado_utc = UTC_TIMESTAMP(6) - INTERVAL 1 HOUR, hold_vence_utc = UTC_TIMESTAMP(6) - INTERVAL 1 SECOND WHERE intento_id = '{intentoWeb}'");
    var trasVencer = await Vender(tVendedor, Pedido(Guid.NewGuid(), 300m, [reservado.S13]));
    var tardia = await ConfirmarWebAsync(pasajero.Publico, pagoWeb);
    Comprobar("vencida la reserva, el mostrador vende y el pago web tardío queda para devolución, sin ticket",
        trasVencer.Estado == 201 && tardia.RequiereDevolucion && tardia.Compra is null && await TicketsDe(reservado) == 1, $"{trasVencer.Estado} {tardia.RequiereDevolucion}");

    var web = await CrearViajeAsync(hoy.AddDays(17), 1);
    var reservaWeb = await Reservar(tPasajero, [web.S13]);
    var pagoConfirmado = await PrepararPagoAsync(Campo(reservaWeb.Cuerpo, "intentoId") ?? "sin");
    var confirmada = await ConfirmarWebAsync(pasajero.Publico, pagoConfirmado);
    var trasWeb = await Vender(tVendedor, Pedido(Guid.NewGuid(), 200m, [web.S23]));
    var comprasWeb = await api.EnviarAsync(HttpMethod.Get, "/api/compras", tPasajero);
    Comprobar("una compra web confirmada sigue en Mis compras y ocupa el asiento para el mostrador",
        confirmada.Compra is not null && comprasWeb.Cuerpo.Contains($"\"{confirmada.Compra.CompraId}\"") && trasWeb.Estado == 409, $"{trasWeb.Estado}");
    var porMostrador = await api.EnviarAsync(HttpMethod.Get, $"{Ventas}/{confirmada.Compra?.CompraId}", tAdmin);
    Comprobar("una compra web no se consulta como venta de mostrador",
        venta.Estado == 201 && porMostrador.Estado == 404, $"{porMostrador.Estado}");

    // ---------- Carreras por el último asiento ----------
    var combinaciones = new (string Nombre, Func<Viaje, string> A, Func<Viaje, string> B, int Ganan)[]
    {
        ("mismo intervalo", v => v.S13, v => v.S13, 1),
        ("intervalo contenido", v => v.S12, v => v.S13, 1),
        ("intervalo que contiene", v => v.S13, v => v.S23, 1),
        ("intervalos adyacentes", v => v.S12, v => v.S23, 2),
    };
    static decimal Precio(Viaje v, string s) => s == v.S13 ? 300m : s == v.S12 ? 100m : 200m;
    var dia = 20;
    foreach (var (nombre, a, b, ganan) in combinaciones)
    {
        var malasWeb = new List<string>();
        var malasMostrador = new List<string>();
        for (var ronda = 0; ronda < 6; ronda++)
        {
            var v = await CrearViajeAsync(hoy.AddDays(dia++), 1);
            var carrera = await Task.WhenAll(Reservar(tPasajero, [a(v)]), Vender(tVendedor, Pedido(Guid.NewGuid(), Precio(v, b(v)), [b(v)])));
            if (carrera.Count(r => r.Estado == 201) != ganan || carrera.Any(r => r.Estado is not (201 or 409)))
                malasWeb.Add($"#{ronda}: {carrera[0].Estado},{carrera[1].Estado} {carrera[1].Cuerpo}");

            var m = await CrearViajeAsync(hoy.AddDays(dia++), 1);
            carrera = await Task.WhenAll(Vender(tVendedor, Pedido(Guid.NewGuid(), Precio(m, a(m)), [a(m)])), Vender(tColega, Pedido(Guid.NewGuid(), Precio(m, b(m)), [b(m)])));
            if (carrera.Count(r => r.Estado == 201) != ganan || carrera.Any(r => r.Estado is not (201 or 409)) || await TicketsDe(m) != ganan)
                malasMostrador.Add($"#{ronda}: {carrera[0].Estado},{carrera[1].Estado} {carrera[0].Cuerpo} {carrera[1].Cuerpo}");
        }
        Comprobar($"web contra mostrador, {nombre}: {ganan} confirmada(s) en cada ronda", malasWeb.Count == 0, string.Join("; ", malasWeb));
        Comprobar($"mostrador contra mostrador, {nombre}: {ganan} venta(s) en cada ronda", malasMostrador.Count == 0, string.Join("; ", malasMostrador));
    }

    // La confirmación web compite con el mostrador justo alrededor del vencimiento de la reserva.
    var dobles = new List<string>();
    var ganadores = new List<string>();
    for (var ronda = 0; ronda < 16; ronda++)
    {
        var v = await CrearViajeAsync(hoy.AddDays(dia++), 1);
        var reserva = await Reservar(tPasajero, [v.S13]);
        var id = Campo(reserva.Cuerpo, "intentoId") ?? "sin";
        var pago = await PrepararPagoAsync(id);
        var margen = ronda < 4 ? 600_000 : (ronda - 4) * 15_000;
        await Sql($"UPDATE intento_compra SET creado_utc = UTC_TIMESTAMP(6) - INTERVAL 1 HOUR, hold_vence_utc = UTC_TIMESTAMP(6) + INTERVAL {margen} MICROSECOND WHERE intento_id = '{id}'");
        var confirmacion = Task.Run(() => ConfirmarWebAsync(pasajero.Publico, pago));
        var mostradorTarea = Vender(tVendedor, Pedido(Guid.NewGuid(), 300m, [v.S13]));
        await Task.WhenAll(confirmacion, mostradorTarea);
        var emitidos = await TicketsDe(v);
        var vendio = mostradorTarea.Result.Estado == 201;
        ganadores.Add(confirmacion.Result.Compra is not null ? "web" : vendio ? "mostrador" : "ninguno");
        if (emitidos > 1 || mostradorTarea.Result.Estado is not (201 or 409) || (confirmacion.Result.Compra is not null && vendio))
            dobles.Add($"#{ronda}: tickets={emitidos} mostrador={mostradorTarea.Result.Estado}");
    }
    Comprobar("confirmación web contra mostrador en el vencimiento: nunca dos tickets para el mismo asiento", dobles.Count == 0, string.Join("; ", dobles));
    Console.WriteLine("INFO: ganadores en el vencimiento: web=" + ganadores.Count(g => g == "web") + " mostrador=" + ganadores.Count(g => g == "mostrador") + " ninguno=" + ganadores.Count(g => g == "ninguno"));

    // ---------- Bloqueos y cambios durante la venta ----------
    async Task<((int Estado, string Cuerpo) Respuesta, bool SinCambios)> VenderBloqueadoAsync(object cuerpo, string bloqueo, TimeSpan espera, string? cambio = null)
    {
        var foto = await Foto();
        await using var db = Contexto();
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(bloqueo);
        var enCurso = Vender(tVendedor, cuerpo);
        await Task.Delay(espera);
        if (cambio is not null) await db.Database.ExecuteSqlRawAsync(cambio);
        await tx.CommitAsync();
        var respuesta = await enCurso;
        return (respuesta, await Foto() == foto);
    }
    // S6
    var trabado = await CrearViajeAsync(hoy.AddDays(dia++), 2);
    var pedidoTrabado = Pedido(Guid.NewGuid(), 300m, [trabado.S13]);
    var (vencida, vencidaIgual) = await VenderBloqueadoAsync(pedidoTrabado, "SELECT ultimo FROM contador_entidad WHERE prefijo = 'CO-' FOR UPDATE", TimeSpan.FromSeconds(4));
    var destrabada = await Vender(tVendedor, pedidoTrabado);
    Comprobar("una espera de bloqueo vencida responde 409 ventaConcurrente sin cambios y la misma clave vende después",
        vencida.Estado == 409 && Campo(vencida.Cuerpo, "codigo") == "ventaConcurrente" && vencidaIgual && destrabada.Estado == 201, $"{vencida.Estado} {vencida.Cuerpo} {destrabada.Estado}");
    // S19. La salida queda 1,5 s adelante y tiene que caer en el día de su salida: cerca de la medianoche se espera al día siguiente.
    var ahoraLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, uruguay);
    if (ahoraLocal.TimeOfDay > new TimeSpan(23, 59, 30))
    {
        Console.WriteLine("INFO: S19 espera al cambio de día en Uruguay.");
        await Task.Delay(TimeSpan.FromDays(1) - ahoraLocal.TimeOfDay + TimeSpan.FromSeconds(1));
        ahoraLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, uruguay);
    }
    var porPartir = await CrearViajeAsync(ahoraLocal.Date, 2, TimeSpan.Zero);
    var partida = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, uruguay).AddSeconds(1.5);
    await Sql($"UPDATE servicio SET salida = '{partida:yyyy-MM-dd HH:mm:ss.ffffff}', llegada = '{partida.AddMinutes(1):yyyy-MM-dd HH:mm:ss.ffffff}' WHERE servicio_id = '{porPartir.S13}'");
    var (partio, partioIgual) = await VenderBloqueadoAsync(Pedido(Guid.NewGuid(), 300m, [porPartir.S13]), $"SELECT fecha FROM salida WHERE salida_id = '{porPartir.SalidaId}' FOR UPDATE", TimeSpan.FromSeconds(2.2));
    Comprobar("si el servicio sale mientras la venta espera un bloqueo no se vende (409 servicioYaSalio, sin cambios)",
        partio.Estado == 409 && Campo(partio.Cuerpo, "codigo") == "servicioYaSalio" && partioIgual, $"{partio.Estado} {partio.Cuerpo}");
    // S6, hallazgo 1
    var editado = await CrearViajeAsync(hoy.AddDays(dia++), 2);
    var (corrido, corridoIgual) = await VenderBloqueadoAsync(Pedido(Guid.NewGuid(), 300m, [editado.S13]), $"SELECT fecha FROM salida WHERE salida_id = '{editado.SalidaId}' FOR UPDATE", TimeSpan.FromSeconds(1),
        $"UPDATE servicio SET salida = salida + INTERVAL 1 MINUTE WHERE servicio_id = '{editado.S13}'");
    Comprobar("si el servicio cambia de horario durante la venta se responde 409 ventaConcurrente, no 500",
        corrido.Estado == 409 && Campo(corrido.Cuerpo, "codigo") == "ventaConcurrente" && corridoIgual, $"{corrido.Estado} {corrido.Cuerpo}");
    // S19: la salida cae entre la primera lectura del reloj y la búsqueda de la oferta, que ya no la incluye.
    var fechaCorte = hoy.AddDays(dia++);
    var alCorte = await CrearViajeAsync(fechaCorte, 2);
    var salidaUtc = TimeZoneInfo.ConvertTimeToUtc(fechaCorte.AddHours(9), uruguay);
    async Task<Exception?> CotizarSinOfertaAsync(params DateTime[] lecturas)
    {
        await using var db = Contexto();
        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Compra:HoldMinutos"] = "10" }).Build();
        var intentos = new IntentosCompraRepository(db, new ContadoresRepository(db, new Correlativo()), ParametrosCompra.Desde(configuracion), TimeProvider.System);
        var servicio = new VentasMostradorService(new VentasSoloCotiza(), null!, intentos, new SinOferta(),
            new ParametrosUbicacion { ZonaHoraria = uruguay }, new RelojEscalonado(lecturas));
        return await Capturar(() => servicio.VenderAsync("publico", new SolicitudVentaMostradorDto
        {
            ClaveVenta = Guid.NewGuid(), ImporteEsperado = 300m, Tramos = [new() { Orden = 1, ServicioId = alCorte.S13 }]
        }, CancellationToken.None));
    }
    var justoAlSalir = await CotizarSinOfertaAsync(salidaUtc.AddSeconds(-1), salidaUtc);
    var noOfrecido = await CotizarSinOfertaAsync(salidaUtc.AddSeconds(-1));
    Comprobar("si la hora de salida llega mientras se cotiza se informa que ya salió; sin haber salido sigue siendo una selección no ofrecida",
        justoAlSalir is ServicioYaSalioException && noOfrecido is ArgumentException, $"{justoAlSalir?.GetType().Name} {noOfrecido?.GetType().Name}");

    // ---------- Cambio de rol, agencia o estado mientras se vende ----------
    var cambiante = await CrearViajeAsync(hoy.AddDays(dia++), 4);
    foreach (var (caso, sql, esperado) in new[]
    {
        ("dejó de ser vendedor", $"UPDATE usuario_rol SET rol_id = (SELECT rol_id FROM rol WHERE nombre = 'Cobrador') WHERE usuario_id = '{colega.Id}'", 403),
        ("fue desactivado", $"UPDATE usuario SET activo = 0 WHERE usuario_id = '{colega.Id}'", 403),
        ("perdió su agencia", $"DELETE FROM vendedor_agencia WHERE usuario_id = '{colega.Id}'", 403),
        ("cambió de agencia", $"UPDATE vendedor_agencia SET agencia_id = '{norte}' WHERE usuario_id = '{colega.Id}'", 201),
    })
    {
        antes = await Foto();
        (int Estado, string Cuerpo) r;
        bool esperaba;
        await using (var db = Contexto())
        {
            await using var bloqueo = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT usuario_id FROM usuario WHERE usuario_id = {colega.Id} FOR UPDATE");
            var enCurso = Vender(tColega, Pedido(Guid.NewGuid(), 100m, [cambiante.S12]));
            await Task.Delay(1200);
            esperaba = !enCurso.IsCompleted;
            await db.Database.ExecuteSqlRawAsync(sql);
            await bloqueo.CommitAsync();
            r = await enCurso;
        }
        var correcto = esperado == 403
            ? r.Estado == 403 && await Foto() == antes
            : r.Estado == 201 && Campo(r.Cuerpo, "agencia", "id") == norte;
        Comprobar($"la venta espera el cambio en curso y respeta que el vendedor {caso}", esperaba && correcto, $"{r.Estado} esperaba={esperaba} {r.Cuerpo}");
        await Sql($"UPDATE usuario_rol SET rol_id = (SELECT rol_id FROM rol WHERE nombre = 'Vendedor') WHERE usuario_id = '{colega.Id}'");
        await Sql($"UPDATE usuario SET activo = 1 WHERE usuario_id = '{colega.Id}'");
        await Sql($"DELETE FROM vendedor_agencia WHERE usuario_id = '{colega.Id}'");
        await Sql($"INSERT INTO vendedor_agencia (usuario_id, agencia_id) VALUES ('{colega.Id}', '{centro}')");
    }
    var malas = new List<string>();
    for (var ronda = 0; ronda < 10; ronda++)
    {
        var cuenta = await CrearCuentaAsync(RolIngreso.Vendedor, $"carrera{ronda}");
        await Sql($"INSERT INTO vendedor_agencia (usuario_id, agencia_id) VALUES ('{cuenta.Id}', '{centro}')");
        var token = await api.IngresarAsync(cuenta.Correo, contrasena);
        var v = await CrearViajeAsync(hoy.AddDays(dia++), 1);
        var ventaTarea = Vender(token, Pedido(Guid.NewGuid(), 300m, [v.S13]));
        var cambio = ronda % 2 == 0
            ? api.EnviarAsync(HttpMethod.Put, $"/api/administracion/usuarios/{cuenta.Publico}/rol", tAdmin, new { rol = "Pasajero" })
            : api.EnviarAsync(HttpMethod.Put, $"/api/administracion/usuarios/{cuenta.Publico}/agencia", tAdmin, new { agenciaId = norte });
        await Task.WhenAll(ventaTarea, cambio);
        var r = ventaTarea.Result;
        var agencia = Campo(r.Cuerpo, "agencia", "id");
        var esperados = ronda % 2 == 0
            ? r.Estado is 401 or 403 or 201 && await TicketsDe(v) == (r.Estado == 201 ? 1 : 0)
            : r.Estado == 201 && (agencia == centro || agencia == norte);
        if (!esperados || cambio.Result.Estado != 200) malas.Add($"#{ronda}: venta={r.Estado} cambio={cambio.Result.Estado} {r.Cuerpo}");
    }
    Comprobar("10 rondas de venta contra cambio de rol o de agencia por HTTP: sin errores ni ventas a medias", malas.Count == 0, string.Join("; ", malas));
    var correosVentas = -1L;
    await Capturar(async () => correosVentas = await Escalar("SELECT COUNT(*) FROM correo_saliente c JOIN compra co ON co.pago_id = c.pago_id JOIN venta_mostrador v ON v.compra_id = co.compra_id"));
    Comprobar("ninguna venta de mostrador registró un correo", correosVentas == 0, correosVentas.ToString());

    await ViajesPasadosAsync();
    await ClavesForaneasAsync();

    // ---------- FIN-047: la compra web no toma un servicio que ya salió ----------
    async Task ViajesPasadosAsync()
    {
        const string Intentos = "/api/intentos-compra";
        const string Mensaje = "El servicio ya salió; no se puede comprar.";
        var cliente = await CrearCuentaAsync(RolIngreso.Pasajero, "viajes");
        var token = await api.IngresarAsync(cliente.Correo, contrasena);
        DateTime Local() => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, uruguay);
        static object Seleccion(string[] servicios, Guid? clave = null) => new
        {
            claveCreacion = clave,
            tramos = servicios.Select((s, i) => new { orden = i + 1, servicioId = s }).ToArray()
        };
        Task<(int Estado, string Cuerpo)> Crear(string[] servicios, Guid? clave = null) => api.EnviarAsync(HttpMethod.Post, Intentos, token, Seleccion(servicios, clave));
        Task<(int Estado, string Cuerpo)> Cotizar(string id) => api.EnviarAsync(HttpMethod.Get, $"{Intentos}/{id}/cotizacion", token);
        Task<(int Estado, string Cuerpo)> Pagar(string id, string huella) => api.EnviarAsync(HttpMethod.Post, $"{Intentos}/{id}/pagos", token, new { huellaCotizacionAceptada = huella });
        async Task<string> FotoCompra() => await Foto()
            + await Texto("SELECT pago_id, estado, checkout_url, actualizado_utc FROM pago ORDER BY pago_id")
            + await Texto("SELECT intento_id, hold_vence_utc FROM intento_compra ORDER BY intento_id");
        static string Fecha(DateTime f) => f.ToString("yyyy-MM-dd HH:mm:ss.ffffff", System.Globalization.CultureInfo.InvariantCulture);
        // Adelanta o atrasa la salida del servicio y la copia guardada en los intentos, como si el tiempo hubiera pasado.
        async Task FijarSalida(string servicio, DateTime salida)
        {
            await Sql($"UPDATE servicio SET llegada = '{Fecha(salida.AddMinutes(1))}', salida = '{Fecha(salida)}' WHERE servicio_id = '{servicio}'");
            await Sql($"UPDATE tramo_intento_compra SET llegada = '{Fecha(salida.AddMinutes(1))}', salida = '{Fecha(salida)}' WHERE servicio_id = '{servicio}'");
        }
        // Las pruebas con "ahora" no pueden cruzar la medianoche: la salida tiene que caer en el día de su salida.
        if (Local().TimeOfDay > new TimeSpan(23, 58, 0)) await Task.Delay(TimeSpan.FromDays(1) - Local().TimeOfDay + TimeSpan.FromSeconds(1));

        var casos = new (string Nombre, Func<Task<Viaje>> Crear)[]
        {
            ("de hace tres días", () => CrearViajeAsync(Local().Date.AddDays(-3), 4)),
            ("de ayer", () => CrearViajeAsync(Local().Date.AddDays(-1), 4)),
            ("de hoy ya salido", () => CrearViajeAsync(Local().Date, 4, TimeSpan.Zero)),
            ("que sale en el minuto actual", () => { var a = Local(); return CrearViajeAsync(a.Date, 4, new TimeSpan(a.Hour, a.Minute, 0)); }),
        };
        foreach (var (nombre, crear) in casos)
        {
            var partido = await crear();
            var foto = await FotoCompra();
            var alta = await Crear([partido.S13]);
            var conClave = await Crear([partido.S13], Guid.NewGuid());
            Comprobar($"FIN-047: no se crea un intento de un servicio {nombre} (400, sin cambios)",
                alta.Estado == 400 && alta.Cuerpo == Mensaje && conClave.Estado == 400 && await FotoCompra() == foto, $"{alta.Estado} {alta.Cuerpo}");

            // Un intento vigente cuyo servicio sale después: ni cotización ni pago.
            var viaje = await CrearViajeAsync(Local().Date.AddDays(2), 4);
            var reserva = await Crear([viaje.S13]);
            var id = Campo(reserva.Cuerpo, "intentoId") ?? "sin";
            var huella = Campo((await Cotizar(id)).Cuerpo, "huellaCotizacion") ?? new string('A', 64);
            var origen = await crear();
            var salida = DateTime.Parse((await Texto($"SELECT DATE_FORMAT(salida, '%Y-%m-%d %H:%i:%s') FROM servicio WHERE servicio_id = '{origen.S13}'")).TrimEnd('|', '\n'), System.Globalization.CultureInfo.InvariantCulture);
            await FijarSalida(viaje.S13, salida);
            foto = await FotoCompra();
            api.OlvidarLlamadas();
            var cotizacion = await Cotizar(id);
            var pago = await Pagar(id, huella);
            Comprobar($"FIN-047: no se cotiza ni se paga un intento de un servicio {nombre} (409, sin cambios ni llamadas al proveedor)",
                reserva.Estado == 201 && cotizacion.Estado == 409 && cotizacion.Cuerpo == Mensaje && pago.Estado == 409 && pago.Cuerpo == Mensaje
                && await FotoCompra() == foto && api.LlamadasExternas == 0, $"{reserva.Estado} {cotizacion.Estado} {pago.Estado} {pago.Cuerpo}");
        }

        var combinado = await CrearViajeAsync(Local().Date, 4, TimeSpan.Zero);
        await FijarSalida(combinado.S23, Local().AddMinutes(1.5));
        await FijarSalida(combinado.S12, Local().AddMinutes(-20));
        var fotoCombinado = await FotoCompra();
        var unTramo = await Crear([combinado.S12, combinado.S23]);
        Comprobar("FIN-047: un viaje de dos tramos con el primero ya salido no se reserva",
            unTramo.Estado == 400 && unTramo.Cuerpo == Mensaje && await FotoCompra() == fotoCombinado, $"{unTramo.Estado} {unTramo.Cuerpo}");

        // Pagos ya iniciados de un servicio que salió.
        async Task<(Viaje Viaje, string Intento, string Huella, string Pago)> ConPagoAsync()
        {
            var v = await CrearViajeAsync(Local().Date.AddDays(2), 4);
            var id = Campo((await Crear([v.S13])).Cuerpo, "intentoId") ?? "sin";
            var huella = Campo((await Cotizar(id)).Cuerpo, "huellaCotizacion") ?? "sin";
            var pagoId = await PrepararPagoAsync(id);
            await Sql($"UPDATE pago SET estado = 'Pendiente', checkout_url = 'https://www.mercadopago.com.uy/checkout/prueba' WHERE pago_id = '{pagoId}'");
            return (v, id, huella, pagoId);
        }
        var pendiente = await ConPagoAsync();
        // Las tres respuestas que llevan el checkout de un pago pendiente: pago actual, pendiente y sincronización.
        async Task<JsonElement[]> PagosAsync(string id)
        {
            var actual = await api.EnviarAsync(HttpMethod.Get, $"{Intentos}/{id}/pagos/actual", token);
            var abierto = await api.EnviarAsync(HttpMethod.Get, $"{Intentos}/pendiente", token);
            var sincronizado = await api.EnviarAsync(HttpMethod.Post, $"{Intentos}/{id}/pagos/sincronizar", token);
            return [JsonDocument.Parse(actual.Cuerpo).RootElement.Clone(),
                JsonDocument.Parse(abierto.Cuerpo).RootElement.GetProperty("pago").Clone(),
                JsonDocument.Parse(sincronizado.Cuerpo).RootElement.GetProperty("pago").Clone()];
        }
        static string Campos(JsonElement pago) => string.Join(",", pago.EnumerateObject().Select(p => p.Name));
        const string CamposPago = "pagoId,intentoId,estado,importe,moneda,checkoutUrl,holdVenceEn";
        var sinSalir = await PagosAsync(pendiente.Intento);
        Comprobar("FIN-047: antes de salir, las respuestas de un pago pendiente llevan el checkout y los mismos campos",
            sinSalir.All(p => Campos(p) == CamposPago && p.GetProperty("checkoutUrl").GetString() == "https://www.mercadopago.com.uy/checkout/prueba"),
            string.Join(" ", sinSalir.Select(p => p.GetRawText())));
        // Sincronizar cuando Mercado Pago sí responde pasa por la conciliación y sus repositorios reales.
        var ordenPendiente = (await Texto($"SELECT orden_proveedor_id FROM pago WHERE pago_id = '{pendiente.Pago}'")).TrimEnd('|', '\n');
        var conciliadoAntes = await SincronizarConOrdenAsync(cliente.Publico, pendiente.Intento, pendiente.Pago, ordenPendiente);
        Comprobar("FIN-047: antes de salir, el pago conciliado conserva su checkout",
            conciliadoAntes is { ServicioSalido: false, CheckoutUrl: not null, Estado: EstadoPago.Pendiente });
        await FijarSalida(pendiente.Viaje.S13, Local().Date.AddDays(-1).AddHours(9));
        var antesPago = await FotoCompra();
        api.OlvidarLlamadas();
        var reintento = await Pagar(pendiente.Intento, pendiente.Huella);
        Comprobar("FIN-047: repetir el inicio de un pago pendiente de un servicio salido no entrega el checkout",
            reintento.Estado == 409 && reintento.Cuerpo == Mensaje && await FotoCompra() == antesPago && api.LlamadasExternas == 0, $"{reintento.Estado} {reintento.Cuerpo}");
        api.OlvidarLlamadas();
        var actual = await api.EnviarAsync(HttpMethod.Get, $"{Intentos}/{pendiente.Intento}/pagos/actual", token);
        var sinTerminar = await api.EnviarAsync(HttpMethod.Get, $"{Intentos}/pendiente", token);
        var sincronizacion = await api.EnviarAsync(HttpMethod.Post, $"{Intentos}/{pendiente.Intento}/pagos/sincronizar", token);
        Comprobar("FIN-047: el pago de un servicio salido se sigue consultando y sincronizando con el proveedor",
            actual.Estado == 200 && sinTerminar.Estado == 200 && sincronizacion.Cuerpo != Mensaje && api.LlamadasExternas > 0, $"{actual.Estado} {sinTerminar.Estado} {sincronizacion.Estado}");
        var salidos = await PagosAsync(pendiente.Intento);
        Comprobar("FIN-047: ninguna respuesta entrega el checkout de un pago pendiente de un viaje salido, y lo indican sin cambiar el estado",
            salidos.All(p => p.GetProperty("checkoutUrl").ValueKind == JsonValueKind.Null && p.GetProperty("estado").GetString() == "pendiente"
                && p.TryGetProperty("servicioSalido", out var s) && s.GetBoolean()),
            string.Join(" ", salidos.Select(p => p.GetRawText())));
        var conciliado = await SincronizarConOrdenAsync(cliente.Publico, pendiente.Intento, pendiente.Pago, ordenPendiente);
        Comprobar("FIN-047: la conciliación de un pago pendiente de un viaje salido tampoco entrega el checkout",
            conciliado is { ServicioSalido: true, CheckoutUrl: null, Estado: EstadoPago.Pendiente });
        // El viaje puede salir mientras Mercado Pago crea la orden: el registro que se devuelve lleva la salida para ocultar el checkout.
        await using (var db = Contexto())
        {
            var contadores = new ContadoresRepository(db, new Correlativo());
            var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Compra:HoldMinutos"] = "10" }).Build();
            var intentos = new IntentosCompraRepository(db, contadores, ParametrosCompra.Desde(configuracion), TimeProvider.System);
            var pagos = new PagosRepository(db, intentos, contadores, new Correlativo(), TimeProvider.System, new ParametrosUbicacion { ZonaHoraria = uruguay });
            var guardado = await db.Set<Pago>().AsNoTracking().SingleAsync(p => p.Id == pendiente.Pago);
            var registro = await pagos.RegistrarOrdenAsync(cliente.Publico, pendiente.Pago, new OrdenCheckoutMercadoPago
            {
                Id = ordenPendiente, ReferenciaExterna = guardado.ReferenciaExterna, Importe = guardado.ImporteEsperado, ImportePagado = 0m,
                Moneda = "UYU", Estado = EstadoPago.Pendiente, CheckoutUrl = guardado.CheckoutUrl
            });
            Comprobar("FIN-047: registrar la orden de un viaje ya salido informa su salida", registro.Salida <= Local(), $"{registro.Salida}");
        }
        var aprobado = await ConfirmarWebAsync(cliente.Publico, pendiente.Pago);
        Comprobar("FIN-047: un pago aprobado de un servicio que salió mientras se pagaba se confirma como antes",
            aprobado.Compra is not null && !aprobado.RequiereDevolucion);

        var rechazado = await ConPagoAsync();
        await Sql($"UPDATE pago SET estado = 'Rechazado', checkout_url = NULL WHERE pago_id = '{rechazado.Pago}'");
        await FijarSalida(rechazado.Viaje.S13, Local().Date.AddDays(-1).AddHours(9));
        antesPago = await FotoCompra();
        api.OlvidarLlamadas();
        var trasRechazo = await Pagar(rechazado.Intento, rechazado.Huella);
        Comprobar("FIN-047: tras un rechazo no se reintenta el pago de un servicio salido",
            trasRechazo.Estado == 409 && trasRechazo.Cuerpo == Mensaje && await FotoCompra() == antesPago && api.LlamadasExternas == 0, $"{trasRechazo.Estado} {trasRechazo.Cuerpo}");

        var sinPago = await CrearViajeAsync(Local().Date.AddDays(2), 4);
        var porCancelar = Campo((await Crear([sinPago.S13])).Cuerpo, "intentoId") ?? "sin";
        await FijarSalida(sinPago.S13, Local().Date.AddDays(-1).AddHours(9));
        var cancelacion = await api.EnviarAsync(HttpMethod.Post, $"{Intentos}/{porCancelar}/cancelacion", token);
        Comprobar("FIN-047: un intento de un servicio salido se puede cancelar", cancelacion.Estado == 204, $"{cancelacion.Estado} {cancelacion.Cuerpo}");

        // La salida ocurre mientras la solicitud espera un bloqueo.
        async Task<((int Estado, string Cuerpo) Respuesta, bool SinCambios)> EsperandoAsync(string bloqueo, DateTime salida, Func<Task<(int Estado, string Cuerpo)>> solicitar, string? soltar = null)
        {
            var foto = await FotoCompra();
            await using var db = Contexto();
            await db.Database.OpenConnectionAsync();
            await using var tx = soltar is null ? await db.Database.BeginTransactionAsync() : null;
            await db.Database.ExecuteSqlRawAsync(bloqueo);
            var enCurso = solicitar();
            var falta = salida - Local() + TimeSpan.FromSeconds(0.7);
            await Task.Delay(falta > TimeSpan.Zero ? falta : TimeSpan.Zero);
            var esperaba = !enCurso.IsCompleted;
            if (tx is not null) await tx.CommitAsync(); else await db.Database.ExecuteSqlRawAsync(soltar!);
            var respuesta = await enCurso;
            if (!esperaba) respuesta = (-1, "la solicitud no esperó: " + respuesta.Cuerpo);
            return (respuesta, await FotoCompra() == foto);
        }
        foreach (var (nombre, servicio, bloqueo) in new (string, Func<Viaje, string>, Func<Viaje, string>)[]
        {
            ("la salida", v => v.S13, v => $"SELECT fecha FROM salida WHERE salida_id = '{v.SalidaId}' FOR UPDATE"),
            ("el contador", v => v.S13, _ => "SELECT ultimo FROM contador_entidad WHERE prefijo = 'IC-' FOR UPDATE"),
            // Estas dos filas recién se piden al insertar: MySQL bloquea las filas padre de las claves foráneas.
            ("la cuenta del pasajero", v => v.S13, _ => $"SELECT usuario_id FROM usuario WHERE usuario_id = '{cliente.Id}' FOR UPDATE"),
            ("el servicio sin asientos numerados", v => v.S34, v => $"SELECT servicio_id FROM servicio WHERE servicio_id = '{v.S34}' FOR UPDATE"),
        })
        {
            var v = await CrearViajeAsync(Local().Date, 4, TimeSpan.Zero);
            var salida = Local().AddSeconds(2);
            await FijarSalida(servicio(v), salida);
            var (r, igual) = await EsperandoAsync(bloqueo(v), salida, () => Crear([servicio(v)]));
            Comprobar($"FIN-047: el servicio sale mientras la reserva espera {nombre}: 400 sin cambios", r.Estado == 400 && r.Cuerpo == Mensaje && igual, $"{r.Estado} {r.Cuerpo}");
        }
        {
            var v = await CrearViajeAsync(Local().Date, 4, TimeSpan.Zero);
            var salida = Local().AddSeconds(2);
            await FijarSalida(v.S13, salida);
            var (r, igual) = await EsperandoAsync($"SELECT servicio_id FROM servicio WHERE servicio_id = '{v.S13}' FOR UPDATE", salida,
                () => Vender(tVendedor, Pedido(Guid.NewGuid(), 300m, [v.S13])));
            Comprobar("FIN-047: el servicio sale mientras la venta de mostrador espera al guardar: 409 sin cambios",
                r.Estado == 409 && Campo(r.Cuerpo, "codigo") == "servicioYaSalio" && igual, $"{r.Estado} {r.Cuerpo}");
        }
        // A. Repetir la clave tampoco devuelve el intento guardado si el servicio sale mientras se espera la salida.
        {
            var v = await CrearViajeAsync(Local().Date, 4, TimeSpan.Zero);
            var salida = Local().AddSeconds(2.2);
            await FijarSalida(v.S13, salida);
            var clave = Guid.NewGuid();
            var primero = await Crear([v.S13], clave);
            var (r, igual) = await EsperandoAsync($"SELECT fecha FROM salida WHERE salida_id = '{v.SalidaId}' FOR UPDATE", salida, () => Crear([v.S13], clave));
            Comprobar("FIN-047: repetir la clave mientras el servicio sale no devuelve el intento guardado: 400 sin cambios",
                primero.Estado == 201 && r.Estado == 400 && r.Cuerpo == Mensaje && igual, $"{primero.Estado} {r.Estado} {r.Cuerpo}");
        }
        // B. Otra solicitud dejó un pago pendiente mientras esta esperaba el intento: su checkout no se entrega si ya salió.
        {
            var v = await CrearViajeAsync(Local().Date, 4, TimeSpan.Zero);
            var salida = Local().AddSeconds(2.2);
            await FijarSalida(v.S13, salida);
            var id = Campo((await Crear([v.S13])).Cuerpo, "intentoId") ?? "sin";
            var huella = Campo((await Cotizar(id)).Cuerpo, "huellaCotizacion") ?? "sin";
            var pagoAjeno = $"PG-{Random.Shared.Next(30000, 50000)}";
            api.OlvidarLlamadas();
            var (r, _) = await EsperandoAsync($"SELECT intento_id FROM intento_compra WHERE intento_id = '{id}' FOR UPDATE; "
                + "INSERT INTO pago (pago_id, intento_id, importe_esperado, importe_pagado, moneda, estado, clave_creacion, orden_proveedor_id, checkout_url, creado_utc, actualizado_utc) VALUES "
                + $"('{pagoAjeno}', '{id}', 300, 0, 'UYU', 'Pendiente', '{Guid.NewGuid()}', 'orden-{pagoAjeno}', 'https://www.mercadopago.com.uy/checkout/prueba', UTC_TIMESTAMP(6), UTC_TIMESTAMP(6))",
                salida, () => Pagar(id, huella));
            Comprobar("FIN-047: un pago pendiente que aparece mientras se espera el intento no entrega su checkout si el servicio salió: 409",
                huella != "sin" && r.Estado == 409 && r.Cuerpo == Mensaje && api.LlamadasExternas == 0, $"{r.Estado} {r.Cuerpo}");
        }
        foreach (var operacion in new[] { "la cotización", "el pago (intento)", "el pago (contador)", "el pago (al guardar)" })
        {
            var v = await CrearViajeAsync(Local().Date, 4, TimeSpan.Zero);
            var salida = Local().AddSeconds(2.2);
            await FijarSalida(v.S13, salida);
            var id = Campo((await Crear([v.S13])).Cuerpo, "intentoId") ?? "sin";
            var huella = Campo((await Cotizar(id)).Cuerpo, "huellaCotizacion") ?? "sin";
            api.OlvidarLlamadas();
            var (r, igual) = operacion switch
            {
                "la cotización" => await EsperandoAsync("LOCK TABLES tarifa WRITE", salida, () => Cotizar(id), "UNLOCK TABLES"),
                "el pago (intento)" => await EsperandoAsync($"SELECT intento_id FROM intento_compra WHERE intento_id = '{id}' FOR UPDATE", salida, () => Pagar(id, huella)),
                "el pago (al guardar)" => await EsperandoAsync($"SELECT orden FROM tramo_intento_compra WHERE intento_id = '{id}' FOR UPDATE", salida, () => Pagar(id, huella)),
                _ => await EsperandoAsync("SELECT ultimo FROM contador_entidad WHERE prefijo = 'PG-' FOR UPDATE", salida, () => Pagar(id, huella)),
            };
            Comprobar($"FIN-047: el servicio sale mientras {operacion} espera un bloqueo: 409 sin cambios",
                huella != "sin" && r.Estado == 409 && r.Cuerpo == Mensaje && igual && api.LlamadasExternas == 0, $"{r.Estado} {r.Cuerpo}");
        }
    }

    // ---------- FIN-047: las claves foráneas de usuario se comprueban en todas las filas ----------
    async Task ClavesForaneasAsync()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..10];
        var (origen, destino, clave) = ("fk-a-" + sufijo, "fk-b-" + sufijo, Guid.NewGuid().ToString());
        await Sql($"INSERT INTO parada (parada_id, nombre) VALUES ('{origen}', 'FK A {sufijo}'), ('{destino}', 'FK B {sufijo}')");
        string Intento(string id, string usuario, string claveSql, string canal = "Web") =>
            "INSERT INTO intento_compra (intento_id, usuario_id, canal, clave_creacion, creado_utc, hold_vence_utc) VALUES "
            + $"('{id}', {usuario}, '{canal}', {claveSql}, '2026-01-01 00:00:00', '2026-01-01 00:10:00')";
        string Abonos(string id, string pasajero, bool vigente, string itinerario) =>
            "INSERT INTO asignacion_abonos (asignacion_id, pasajero_id, origen_id, destino_id, clave_itinerario, vigente_desde, vigente_hasta, generacion, suspendida, vigente, creado_utc, reemplazada_utc) VALUES "
            + $"('{id}-{sufijo}', '{pasajero}', '{origen}', '{destino}', '{itinerario}', '2026-12-01', '2026-12-31', 1, 0, {(vigente ? "1, UTC_TIMESTAMP(6), NULL" : "NULL, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)")})";
        async Task<bool> Rechaza(string sql, int numero) =>
            await Capturar(() => Sql(sql)) is MySql.Data.MySqlClient.MySqlException e && e.Number == numero;
        const string Contar = "SELECT (SELECT COUNT(*) FROM intento_compra WHERE usuario_id = 'US-99999') + (SELECT COUNT(*) FROM asignacion_abonos WHERE pasajero_id = 'US-99999')";
        var (i1, i2, i3) = ("IC-90001", "IC-90002", "IC-90003");
        await Sql($"DELETE FROM intento_compra WHERE intento_id IN ('{i1}', '{i2}', '{i3}', 'IC-90004', 'IC-90005', 'IC-90010', 'IC-90011')");

        Comprobar("FIN-047: no se inserta un intento de un usuario inexistente, con ni sin clave",
            await Rechaza(Intento("IC-90010", "'US-99999'", "NULL"), 1452) && await Rechaza(Intento("IC-90011", "'US-99999'", $"'{clave}'"), 1452) && await Escalar(Contar) == 0);
        await Sql("DELETE FROM intento_compra WHERE usuario_id = 'US-99999'");
        await Sql(Intento(i1, $"'{pasajero.Id}'", "NULL"));
        await Sql(Intento(i2, $"'{pasajero.Id}'", $"'{clave}'"));
        Comprobar("FIN-047: no se cambia un intento a un usuario inexistente, con ni sin clave",
            await Rechaza($"UPDATE intento_compra SET usuario_id = 'US-99999' WHERE intento_id = '{i1}'", 1452)
            && await Rechaza($"UPDATE intento_compra SET usuario_id = 'US-99999' WHERE intento_id = '{i2}'", 1452) && await Escalar(Contar) == 0);
        var otraClave = await Capturar(async () =>
        {
            await Sql(Intento(i3, $"'{admin.Id}'", $"'{clave}'"));
            await Sql(Intento("IC-90004", $"'{pasajero.Id}'", "NULL"));
            await Sql(Intento("IC-90005", "NULL", "NULL", "Mostrador"));
        });
        Comprobar("FIN-047: la clave de creación sigue siendo única por usuario y la venta de mostrador sin usuario es válida",
            await Rechaza(Intento("IC-90006", $"'{pasajero.Id}'", $"'{clave}'"), 1062) && otraClave is null, otraClave?.Message);

        var itinerario = origen + ">" + destino;
        Comprobar("FIN-047: no se insertan abonos de un pasajero inexistente, vigentes ni reemplazados",
            await Rechaza(Abonos("x1", "US-99999", true, itinerario), 1452) && await Rechaza(Abonos("x2", "US-99999", false, itinerario), 1452) && await Escalar(Contar) == 0);
        await Sql("DELETE FROM asignacion_abonos WHERE pasajero_id = 'US-99999'");
        await Sql(Abonos("v", pasajero.Id, true, itinerario));
        await Sql(Abonos("r", pasajero.Id, false, itinerario));
        Comprobar("FIN-047: no se cambian abonos a un pasajero inexistente, vigentes ni reemplazados",
            await Rechaza($"UPDATE asignacion_abonos SET pasajero_id = 'US-99999' WHERE asignacion_id = 'v-{sufijo}'", 1452)
            && await Rechaza($"UPDATE asignacion_abonos SET pasajero_id = 'US-99999' WHERE asignacion_id = 'r-{sufijo}'", 1452) && await Escalar(Contar) == 0);
        var historial = await Capturar(async () =>
        {
            await Sql(Abonos("r2", pasajero.Id, false, itinerario));
            await Sql(Abonos("o", admin.Id, true, itinerario));
        });
        Comprobar("FIN-047: sigue habiendo un solo conjunto vigente por pasajero, itinerario y mes, y el historial se conserva",
            await Rechaza(Abonos("v2", pasajero.Id, true, itinerario), 1062) && historial is null, historial?.Message);

        var expuestas = await Texto("SELECT u.TABLE_NAME, u.INDEX_NAME FROM information_schema.STATISTICS u "
            + "JOIN information_schema.KEY_COLUMN_USAGE k ON k.TABLE_SCHEMA = u.TABLE_SCHEMA AND k.TABLE_NAME = u.TABLE_NAME AND k.COLUMN_NAME = u.COLUMN_NAME AND k.REFERENCED_TABLE_NAME IS NOT NULL "
            + "WHERE u.TABLE_SCHEMA = DATABASE() AND u.NON_UNIQUE = 0 AND u.SEQ_IN_INDEX = 1 AND EXISTS (SELECT 1 FROM information_schema.STATISTICS o "
            + "WHERE o.TABLE_SCHEMA = u.TABLE_SCHEMA AND o.TABLE_NAME = u.TABLE_NAME AND o.INDEX_NAME = u.INDEX_NAME AND o.SEQ_IN_INDEX > 1 AND o.NULLABLE = 'YES')");
        Comprobar("FIN-047: ningún índice único que empieza por una columna de clave foránea tiene otra columna anulable", expuestas == "", expuestas);

        foreach (var (nombre, consulta) in new[]
        {
            ("idempotencia del intento", $"SELECT * FROM intento_compra WHERE usuario_id = '{pasajero.Id}' AND clave_creacion = '{clave}'"),
            ("compras del pasajero", $"SELECT * FROM intento_compra WHERE usuario_id = '{pasajero.Id}'"),
            ("conjunto vigente", $"SELECT * FROM asignacion_abonos WHERE pasajero_id = '{pasajero.Id}' AND clave_itinerario = '{itinerario}' AND vigente_desde = '2026-12-01' AND vigente = 1"),
            ("abonos vigentes del pasajero", $"SELECT * FROM asignacion_abonos WHERE pasajero_id = '{pasajero.Id}' AND vigente = 1"),
        })
        {
            var plan = await Texto("EXPLAIN FORMAT=TRADITIONAL " + consulta);
            var columnas = plan.Split('|');
            Console.WriteLine($"INFO: EXPLAIN {nombre}: {plan.TrimEnd()}");
            Comprobar($"FIN-047: la consulta de {nombre} usa un índice", columnas.Length > 6 && columnas[6] != "NULL", plan);
        }
    }

    Task<long> TicketsDe(Viaje v) => Escalar("SELECT COUNT(*) FROM ticket t JOIN compra_servicio cs ON cs.compra_servicio_id = t.compra_servicio_id "
        + $"JOIN tramo_intento_compra ti ON ti.intento_id = cs.intento_id AND ti.orden = cs.orden WHERE ti.salida_id = '{v.SalidaId}'");

    // Pago web reservado sin proveedor: las mismas filas que deja PagosRepository.ReservarAsync más su orden.
    async Task<string> PrepararPagoAsync(string intentoId)
    {
        await using var db = Contexto();
        await using var tx = await db.Database.BeginTransactionAsync();
        var tramos = await db.TramosIntentoCompra.AsNoTracking().Where(t => t.IntentoId == intentoId).OrderBy(t => t.Orden).ToListAsync();
        var ahora = DateTime.UtcNow;
        var pago = new Pago
        {
            Id = await new ContadoresRepository(db, new Correlativo()).IncrementarAsync("PG-"), IntentoId = intentoId,
            ImporteEsperado = tramos.Sum(t => t.Importe), Moneda = "UYU", Estado = EstadoPago.Desconocido,
            ClaveCreacion = Guid.NewGuid(), OrdenProveedorId = "orden-" + Guid.NewGuid().ToString("N"), CreadoUtc = ahora, ActualizadoUtc = ahora
        };
        db.Add(pago);
        db.AddRange(tramos.Select(t => new TramoPago { PagoId = pago.Id, IntentoId = intentoId, Orden = t.Orden, Importe = t.Importe }));
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return pago.Id;
    }

    // La sincronización real (servicio, repositorios y MySQL) con un proveedor simulado que informa la orden pendiente.
    async Task<PagoResponseDto> SincronizarConOrdenAsync(string publico, string intentoId, string pagoId, string ordenId)
    {
        await using var db = Contexto();
        var pago = await db.Set<Pago>().AsNoTracking().SingleAsync(p => p.Id == pagoId);
        var contadores = new ContadoresRepository(db, new Correlativo());
        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Compra:HoldMinutos"] = "10" }).Build();
        var intentos = new IntentosCompraRepository(db, contadores, ParametrosCompra.Desde(configuracion), TimeProvider.System);
        var confirmaciones = new ConfirmacionesCompraRepository(db, intentos, contadores, TimeProvider.System, ParametrosCorreos.Desde(configuracion));
        var proveedor = new OrdenPendiente(new OrdenCheckoutMercadoPago
        {
            Id = ordenId, ReferenciaExterna = pago.ReferenciaExterna, Importe = pago.ImporteEsperado, ImportePagado = 0m,
            Moneda = "UYU", Estado = EstadoPago.Pendiente, CheckoutUrl = "https://www.mercadopago.com.uy/checkout/prueba"
        });
        var servicio = new ConciliacionesPagoService(confirmaciones, proveedor, TimeProvider.System, new ParametrosUbicacion { ZonaHoraria = uruguay });
        return (await servicio.SincronizarAsync(publico, intentoId)).Pago;
    }

    async Task<ResultadoConciliacionPago> ConfirmarWebAsync(string publico, string pagoId)
    {
        await using var db = Contexto();
        var pago = await db.Set<Pago>().AsNoTracking().SingleAsync(p => p.Id == pagoId);
        var contadores = new ContadoresRepository(db, new Correlativo());
        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Compra:HoldMinutos"] = "10" }).Build();
        var intentos = new IntentosCompraRepository(db, contadores, ParametrosCompra.Desde(configuracion), TimeProvider.System);
        var confirmaciones = new ConfirmacionesCompraRepository(db, intentos, contadores, TimeProvider.System, ParametrosCorreos.Desde(configuracion));
        return await confirmaciones.ConciliarAsync(publico, pagoId, new OrdenCheckoutMercadoPago
        {
            Id = pago.OrdenProveedorId!, ReferenciaExterna = pago.ReferenciaExterna, Importe = pago.ImporteEsperado,
            ImportePagado = pago.ImporteEsperado, Moneda = "UYU", Estado = EstadoPago.Aprobado
        });
    }

    // Un viaje propio: tres paradas de una salida con asientos (P1→P2, P2→P3, P1→P3) y un tramo sin asientos P3→P4.
    async Task<Viaje> CrearViajeAsync(DateTime fecha, int asientos, TimeSpan? inicio = null)
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        await using var db = Contexto();
        await using var tx = await db.Database.BeginTransactionAsync();
        var paradas = Enumerable.Range(1, 4).Select(n => new Parada { Nombre = $"P{n} {sufijo}" }).ToArray();
        var salida = new Salida { Id = await new ContadoresRepository(db, new Correlativo()).IncrementarAsync("SA-"), Fecha = DateOnly.FromDateTime(fecha) };
        var t12 = new Tramo { OrigenId = paradas[0].Id, DestinoId = paradas[1].Id };
        var t23 = new Tramo { OrigenId = paradas[1].Id, DestinoId = paradas[2].Id };
        var t13 = new Tramo { OrigenId = paradas[0].Id, DestinoId = paradas[2].Id };
        var t34 = new Tramo { OrigenId = paradas[2].Id, DestinoId = paradas[3].Id };
        var comienzo = fecha.Date.Add(inicio ?? TimeSpan.FromHours(9));
        Servicio Con(Tramo tramo, int desde, int hasta, int embarque, int desembarque) => new()
        {
            TramoId = tramo.Id, Salida = comienzo.AddMinutes(desde), Llegada = comienzo.AddMinutes(hasta), Capacidad = 30,
            PoliticaAsiento = PoliticaAsiento.AsignacionAutomatica, SalidaId = salida.Id, OrdenEmbarque = embarque, OrdenDesembarque = desembarque
        };
        var s12 = Con(t12, 0, 30, 1, 2);
        var s23 = Con(t23, 40, 60, 2, 3);
        var s13 = Con(t13, 0, 60, 1, 3);
        var s34 = new Servicio { TramoId = t34.Id, Salida = comienzo.AddMinutes(70), Llegada = comienzo.AddMinutes(90), Capacidad = 30, PoliticaAsiento = PoliticaAsiento.SinAsiento };
        db.AddRange(paradas);
        db.AddRange(t12, t23, t13, t34);
        db.Add(salida);
        db.AddRange(Enumerable.Range(1, 3).Select(n => new ParadaSalida { SalidaId = salida.Id, Orden = n, ParadaId = paradas[n - 1].Id }));
        db.AddRange(Enumerable.Range(1, asientos).Select(n => new AsientoSalida { SalidaId = salida.Id, NumeroAsiento = n }));
        db.AddRange(s12, s23, s13, s34);
        foreach (var (tramo, importe) in new[] { (t12, 100m), (t23, 200m), (t13, 300m), (t34, 50m) })
            db.Add(new Tarifa { TramoId = tramo.Id, Importe = importe, VigenteDesde = fecha.Date, VigenteHasta = fecha.Date });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new Viaje(salida.Id, s12.Id, s23.Id, s13.Id, s34.Id, t13.Id, paradas[0].Nombre, paradas[2].Nombre);
    }

    async Task<(string Id, string Publico, string Correo)> CrearCuentaAsync(RolIngreso rol, string nombre)
    {
        await using var db = Contexto();
        var cuentas = new CuentasRepository(db, new ContadoresRepository(db, new Correlativo()), new PasswordHasher<Usuario>());
        var registro = await cuentas.BuscarRolAsync(rol) ?? await cuentas.CrearRolAsync(rol);
        var usuario = await cuentas.CrearUsuarioAsync("Prueba", $"{nombre}.{marca}@example.test", contrasena, registro.Identificador);
        return (usuario.Identificador, usuario.IdentificadorPublico, usuario.Correo);
    }
}

// Reloj que avanza por lectura; la última se repite.
sealed class RelojEscalonado(params DateTime[] lecturasUtc) : TimeProvider
{
    private int _lecturas;
    public override DateTimeOffset GetUtcNow() => new(lecturasUtc[Math.Min(_lecturas++, lecturasUtc.Length - 1)], TimeSpan.Zero);
}

sealed class SinOferta : IItinerariosService
{
    public Task<IReadOnlyList<ItinerarioDto>> BuscarAsync(string? origenId, string? destinoId, DateOnly fecha) =>
        Task.FromResult<IReadOnlyList<ItinerarioDto>>([]);
}

sealed class VentasSoloCotiza : IVentasMostradorRepository
{
    public async Task<(string VentaId, bool Reutilizada)> VenderAsync(string identificadorPublico, VentaPedida pedida,
        Func<Task<VendedorAutorizado>> autorizar, Func<Task<OfertaMostrador>> cotizar, CancellationToken cancellationToken)
    {
        await cotizar();
        throw new InvalidOperationException("La prueba no guarda ventas.");
    }

    public Task<VentaMostradorDetalleDto?> BuscarAsync(string ventaId, string? agenciaId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

sealed record Viaje(string SalidaId, string S12, string S23, string S13, string S34, string Tramo13, string Nombre1, string Nombre3);

sealed class OrdenPendiente(OrdenCheckoutMercadoPago orden) : IMercadoPagoCheckoutClient
{
    public Task<OrdenCheckoutMercadoPago> ConsultarOrdenAsync(string ordenId, string referenciaExternaEsperada, decimal importeEsperado,
        CancellationToken cancellationToken = default) => Task.FromResult(orden);
    public Task<OrdenCheckoutMercadoPago> CrearOrdenAsync(Guid claveIdempotencia, string referenciaExterna, decimal importe, string tituloItem,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<OrdenCheckoutMercadoPago?> BuscarOrdenAsync(string referenciaExternaEsperada, DateTime desdeUtc, DateTime hastaUtc,
        decimal importeEsperado, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task SolicitarDevolucionCompletaAsync(string ordenId, Guid claveIdempotencia, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
    public Task<OrdenCheckoutMercadoPago> CancelarOrdenAsync(string ordenId, Guid claveIdempotencia, string referenciaExternaEsperada,
        decimal importeEsperado, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}

sealed class Api : IDisposable
{
    private readonly Process _proceso;
    private readonly HttpClient _http;
    private TcpListener? _trampa;
    private int _llamadasExternas;

    // Intentos del API de salir a la red (FIN-047): todos terminan en la trampa local.
    public int LlamadasExternas => Volatile.Read(ref _llamadasExternas);
    public void OlvidarLlamadas() => Volatile.Write(ref _llamadasExternas, 0);

    private Api(Process proceso, int puerto)
    {
        _proceso = proceso;
        _http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        { BaseAddress = new Uri($"http://127.0.0.1:{puerto}"), Timeout = TimeSpan.FromSeconds(60) };
        // Production confía en el esquema que declara el proxy (ConfiguracionProxy).
        _http.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
    }

    public static async Task<Api> IniciarAsync(string conexion)
    {
        var escucha = new TcpListener(IPAddress.Loopback, 0);
        escucha.Start();
        var puerto = ((IPEndPoint)escucha.LocalEndpoint).Port;
        escucha.Stop();
        var carpeta = AppContext.BaseDirectory;
        var inicio = new ProcessStartInfo("dotnet", $"\"{Path.Combine(carpeta, "API-Berruti.dll")}\" --urls http://127.0.0.1:{puerto}")
        { WorkingDirectory = carpeta, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        inicio.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        inicio.Environment["ConnectionStrings__Berruti"] = conexion;
        inicio.Environment["Jwt__Key"] = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        // Credencial ficticia: los controladores de pago la exigen para construirse y ningún pedido de esta suite sale a la red.
        inicio.Environment["MercadoPago__AccessToken"] = "sin-proveedor-en-esta-suite";
        inicio.Environment["MercadoPago__TestCredentialOriginConfirmed"] = "true";
        inicio.Environment["MercadoPago__ExpectedSellerId"] = "1";
        inicio.Environment["MercadoPago__ExpectedSiteId"] = "MLU";
        var trampa = new TcpListener(IPAddress.Loopback, 0);
        trampa.Start();
        var proxy = $"http://127.0.0.1:{((IPEndPoint)trampa.LocalEndpoint).Port}";
        inicio.Environment["HTTPS_PROXY"] = proxy;
        inicio.Environment["HTTP_PROXY"] = proxy;
        var proceso = Process.Start(inicio)!;
        proceso.OutputDataReceived += (_, _) => { };
        proceso.ErrorDataReceived += (_, _) => { };
        proceso.BeginOutputReadLine();
        proceso.BeginErrorReadLine();
        var api = new Api(proceso, puerto) { _trampa = trampa };
        _ = api.AtenderTrampaAsync();
        for (var intento = 0; intento < 100; intento++)
        {
            if (proceso.HasExited) throw new InvalidOperationException($"El API terminó al arrancar ({proceso.ExitCode}).");
            try { using var _ = await api._http.GetAsync("/api/autenticacion/identidad"); return api; }
            catch (HttpRequestException) { await Task.Delay(200); }
        }
        api.Dispose();
        throw new InvalidOperationException("El API no respondió.");
    }

    private async Task AtenderTrampaAsync()
    {
        try
        {
            while (true)
            {
                using var conexion = await _trampa!.AcceptTcpClientAsync();
                Interlocked.Increment(ref _llamadasExternas);
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
    }

    public async Task<(int Estado, string Cuerpo)> EnviarAsync(HttpMethod metodo, string ruta, string? token, object? cuerpo = null)
    {
        using var solicitud = new HttpRequestMessage(metodo, ruta);
        if (token is not null) solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (cuerpo is not null && metodo != HttpMethod.Get) solicitud.Content = JsonContent.Create(cuerpo);
        using var respuesta = await _http.SendAsync(solicitud);
        return ((int)respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync());
    }

    public async Task<string> IngresarAsync(string correo, string contrasena)
    {
        var (estado, cuerpo) = await EnviarAsync(HttpMethod.Post, "/api/autenticacion/ingreso", null, new { correo, contrasena });
        if (estado != 200) throw new InvalidOperationException($"Ingreso de prueba rechazado ({estado}).");
        return JsonDocument.Parse(cuerpo).RootElement.GetProperty("token").GetString()!;
    }

    public void Dispose()
    {
        if (!_proceso.HasExited) _proceso.Kill(entireProcessTree: true);
        _proceso.Dispose();
        _http.Dispose();
        _trampa?.Stop();
    }
}
