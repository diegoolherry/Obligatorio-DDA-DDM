using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using API_Berruti.Data;
using API_Berruti.DTOs.Authentication;
using API_Berruti.Models.Authentication;
using API_Berruti.Models.Location;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Repositories.Operational;
using API_Berruti.Security.Authentication;
using API_Berruti.Services.Correos;
using API_Berruti.Services.Identifiers;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;

// FIN-048-01: lugares parados, comprobados por HTTP contra el API real (proceso aparte) y MySQL real. Lo nuevo del
// contrato y del esquema se comprueba solo por JSON y SQL. La confirmación web usa el repositorio real y una orden
// simulada (no hay Mercado Pago). Usa SOLO la base de prueba dedicada de compras. Sin los flags no abre conexiones.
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
        for (var i = 0; i < lector.FieldCount; i++)
            salida.Append(lector.IsDBNull(i) ? "NULL" : Convert.ToString(lector.GetValue(i), CultureInfo.InvariantCulture)).Append('|');
        salida.Append('\n');
    }
    return salida.ToString();
}
async Task<long> Escalar(string sql)
{
    try { return long.Parse((await Texto(sql)).Split('|')[0], CultureInfo.InvariantCulture); }
    catch (Exception) { return -1; }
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

try
{
    if (migrar) await MigracionAsync(); else await RecorridoAsync();
}
catch (Exception e)
{
    Comprobar("la suite termina sin excepciones", false, e.GetType().Name + " " + e.Message);
}
Console.WriteLine($"{pruebas - fallos}/{pruebas} PASS, {fallos} FAIL.");
return fallos == 0 ? 0 : 1;

// ---------------------------------------------------------------------------------------------------------------------
// Migración sobre una base poblada con el esquema de 358279a.
async Task MigracionAsync()
{
    const string Anterior = "20261226232715_IndicesClavesForaneas";
    if (await Escalar("SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE()") != 0)
        throw new InvalidOperationException("--migrate requiere una base de prueba vacía; no se limpia nada.");
    async Task MigrarA(string? destino)
    {
        await using var db = Contexto();
        if (destino is null) await db.Database.MigrateAsync();
        else await db.GetService<IMigrator>().MigrateAsync(destino);
    }
    await MigrarA(Anterior);
    await SembrarAnteriorAsync();

    // Solo las columnas anteriores: las filas guardadas no pueden cambiar.
    var tablas = new[] { "vehiculo", "intento_compra", "tramo_intento_compra", "hold_asiento", "pago", "tramo_pago", "compra", "compra_servicio", "ticket", "venta_mostrador", "servicio" };
    var columnas = new Dictionary<string, string>();
    foreach (var tabla in tablas)
        columnas[tabla] = (await Texto($"SELECT GROUP_CONCAT(COLUMN_NAME ORDER BY ORDINAL_POSITION) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = '{tabla}'")).TrimEnd('|', '\n');
    async Task<string> Contenido()
    {
        var todo = new StringBuilder();
        foreach (var tabla in tablas) todo.Append(tabla).Append('\n').Append(await Texto($"SELECT {columnas[tabla]} FROM {tabla} ORDER BY 1, 2"));
        return todo.ToString();
    }
    var antes = await Contenido();

    var error = await Capturar(() => MigrarA(null));
    Comprobar("la migración se aplica sobre una base poblada", error is null, error?.Message);
    Comprobar("las filas guardadas no cambian", await Contenido() == antes);
    Comprobar("los cuatro modelos quedan con máximo de parados 0",
        await Texto("SELECT vehiculo_id, maximo_parados FROM vehiculo ORDER BY 1") == "VE-22|0|\nVE-28|0|\nVE-42|0|\nVE-46|0|\n");
    Comprobar("ningún tramo ni intento guardado queda como parado o con aceptación",
        await Escalar("SELECT COUNT(*) FROM tramo_intento_compra WHERE parado <> 0 OR limite_reservado IS NOT NULL") == 0
        && await Escalar("SELECT COUNT(*) FROM intento_compra WHERE acepta_parados <> 0") == 0);

    // La versión anterior del API puede seguir insertando mientras se despliega la nueva.
    var anterior = await Capturar(async () =>
    {
        await Sql("INSERT INTO intento_compra (intento_id, usuario_id, creado_utc, hold_vence_utc) VALUES ('IC-7', 'US-1', '2026-12-01 00:00:00', '2026-12-01 00:10:00')");
        await Sql("INSERT INTO tramo_intento_compra (intento_id, orden, servicio_id, tramo_id, origen_id, origen_nombre, destino_id, destino_nombre, salida, llegada, importe, politica_asiento) VALUES "
            + "('IC-7', 1, 'mig-s0', 'mig-t', 'mig-a', 'A', 'mig-b', 'B', '2026-12-10 08:00:00', '2026-12-10 09:00:00', 100, 'SinAsiento')");
    });
    Comprobar("un alta con las columnas anteriores sigue funcionando", anterior is null, anterior?.Message);

    // Restricciones: lo que ya existía sigue igual de estricto; lo parado es una clase explícita.
    async Task<bool> Rechaza(string sql) => await Capturar(() => Sql(sql)) is not null;
    string Fila(string asiento, string salida, string embarque, string desembarque, string politica, int parado, string limite) =>
        "INSERT INTO tramo_intento_compra (intento_id, orden, servicio_id, tramo_id, origen_id, origen_nombre, destino_id, destino_nombre, salida, llegada, importe, politica_asiento, numero_asiento, salida_id, orden_embarque, orden_desembarque, parado, limite_reservado) VALUES "
        + $"('IC-7', 2, 'mig-s1', 'mig-t', 'mig-a', 'A', 'mig-b', 'B', '2026-12-10 08:00:00', '2026-12-10 09:00:00', 100, '{politica}', {asiento}, {salida}, {embarque}, {desembarque}, {parado}, {limite})";
    foreach (var (caso, sql) in new[]
    {
        ("parado con número de asiento", Fila("1", "'SA-1'", "1", "2", "AsignacionAutomatica", 1, "5")),
        ("parado sin salida", Fila("NULL", "NULL", "NULL", "NULL", "AsignacionAutomatica", 1, "5")),
        ("parado sin límite", Fila("NULL", "'SA-1'", "1", "2", "AsignacionAutomatica", 1, "NULL")),
        ("parado en un viaje sin asientos numerados", Fila("NULL", "'SA-1'", "1", "2", "SinAsiento", 1, "5")),
        ("parado con intervalo invertido", Fila("NULL", "'SA-1'", "2", "1", "AsignacionAutomatica", 1, "5")),
        ("sin asiento y con salida sin ser parado", Fila("NULL", "'SA-1'", "1", "2", "AsignacionAutomatica", 0, "NULL")),
        ("con asiento y sin salida", Fila("1", "NULL", "NULL", "NULL", "AsignacionAutomatica", 0, "NULL")),
    })
        Comprobar($"la base rechaza un tramo {caso}", await Rechaza(sql) && await Escalar("SELECT COUNT(*) FROM tramo_intento_compra WHERE intento_id = 'IC-7' AND orden = 2") == 0);
    Comprobar("la base rechaza un máximo negativo o mayor que 50",
        await Rechaza("UPDATE vehiculo SET maximo_parados = -1 WHERE vehiculo_id = 'VE-22'")
        && await Rechaza("UPDATE vehiculo SET maximo_parados = 51 WHERE vehiculo_id = 'VE-22'"));
    var valida = await Capturar(() => Sql(Fila("NULL", "'SA-1'", "1", "2", "AsignacionAutomatica", 1, "5")));
    Comprobar("la base admite un tramo parado completo", valida is null, valida?.Message);

    var reversa = await Capturar(() => MigrarA(Anterior));
    Comprobar("revertir con un lugar parado guardado falla sin borrar nada",
        reversa is not null && await Escalar("SELECT COUNT(*) FROM tramo_intento_compra WHERE parado = 1") == 1
        && await Escalar("SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND COLUMN_NAME IN ('maximo_parados','acepta_parados','parado','limite_reservado')") == 4,
        reversa?.Message);
    await Capturar(() => Sql("DELETE FROM tramo_intento_compra WHERE intento_id = 'IC-7'"));
    await Capturar(() => Sql("DELETE FROM intento_compra WHERE intento_id = 'IC-7'"));
    var limpia = await Capturar(() => MigrarA(Anterior));
    Comprobar("sin lugares parados Down vuelve al esquema anterior sin cambiar filas", limpia is null && await Contenido() == antes, limpia?.Message);
    var repetida = await Capturar(() => MigrarA(null));
    Comprobar("Up se vuelve a aplicar", repetida is null && await Contenido() == antes, repetida?.Message);

    // Recuperación de un despliegue cortado (docs/how-to/deploy-railway.md): MySQL no revierte el DDL.
    await Capturar(() => MigrarA(Anterior));
    var guion = await GuionAsync();
    Comprobar("el guion tiene un ALTER TABLE por tabla", guion.Count == 3 && guion.All(s => s.StartsWith("ALTER TABLE", StringComparison.Ordinal)), string.Join(" / ", guion));
    for (var aplicadas = 1; aplicadas <= guion.Count; aplicadas++)
    {
        await Capturar(() => MigrarA(Anterior));
        foreach (var sentencia in guion.Take(aplicadas)) await Sql(sentencia);
        var cortada = await Capturar(() => MigrarA(null));
        foreach (var sentencia in guion.Skip(aplicadas)) await Sql(sentencia);
        await Sql("INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`) VALUES ('" + await NombreNuevaAsync() + "', '10.0.11')");
        var recuperada = await Capturar(() => MigrarA(null));
        Comprobar($"cortada tras {aplicadas} ALTER: el siguiente despliegue falla y la recuperación documentada lo resuelve",
            cortada?.Message.Contains("Duplicate check constraint name 'ck_vehiculo_maximo_parados'") == true && recuperada is null && await Contenido() == antes,
            cortada?.Message + " " + recuperada?.Message);
    }

    async Task<string> NombreNuevaAsync()
    {
        await using var db = Contexto();
        return db.Database.GetMigrations().Single(m => m.EndsWith("_LugaresParados", StringComparison.Ordinal));
    }
    async Task<List<string>> GuionAsync()
    {
        await using var db = Contexto();
        var texto = db.GetService<IMigrator>().GenerateScript(Anterior, await NombreNuevaAsync());
        return texto.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("ALTER TABLE", StringComparison.Ordinal)).Select(l => l.TrimEnd(';')).ToList();
    }
}

// Filas como las deja la API de 358279a: reserva web con asiento y sin asiento, y una venta de mostrador con su huella.
async Task SembrarAnteriorAsync()
{
    foreach (var sql in new[]
    {
        "INSERT INTO usuario (usuario_id, identificador_publico, nombre, correo, contrasena, activo, version_credencial) VALUES ('US-1', 'mig-publico', 'Uno', 'mig@example.test', 'hash', 1, 0)",
        "INSERT INTO parada (parada_id, nombre) VALUES ('mig-a', 'Migra A'), ('mig-b', 'Migra B')",
        "INSERT INTO tramo (tramo_id, origen_id, destino_id) VALUES ('mig-t', 'mig-a', 'mig-b')",
        "INSERT INTO salida (salida_id, fecha, vehiculo_id) VALUES ('SA-1', '2026-12-10', 'VE-22')",
        "INSERT INTO parada_salida (salida_id, orden, parada_id) VALUES ('SA-1', 1, 'mig-a'), ('SA-1', 2, 'mig-b')",
        "INSERT INTO asiento_salida (salida_id, numero_asiento) VALUES ('SA-1', 1)",
        "INSERT INTO servicio (servicio_id, tramo_id, salida, llegada, capacidad, politica_asiento, salida_id, orden_embarque, orden_desembarque) VALUES "
            + "('mig-s1', 'mig-t', '2026-12-10 08:00:00', '2026-12-10 09:00:00', 22, 'AsignacionAutomatica', 'SA-1', 1, 2), "
            + "('mig-s0', 'mig-t', '2026-12-10 08:00:00', '2026-12-10 09:00:00', 1, 'SinAsiento', NULL, NULL, NULL)",
        "INSERT INTO intento_compra (intento_id, usuario_id, canal, creado_utc, hold_vence_utc, clave_creacion) VALUES "
            + "('IC-1', 'US-1', 'Web', '2026-12-01 00:00:00', '2026-12-01 00:10:00', '11111111-1111-1111-1111-111111111111'), "
            + "('IC-2', NULL, 'Mostrador', '2026-12-01 00:00:00', '2026-12-01 00:00:00.000001', NULL)",
        "INSERT INTO tramo_intento_compra (intento_id, orden, servicio_id, tramo_id, origen_id, origen_nombre, destino_id, destino_nombre, salida, llegada, importe, politica_asiento, numero_asiento, salida_id, orden_embarque, orden_desembarque) VALUES "
            + "('IC-1', 1, 'mig-s1', 'mig-t', 'mig-a', 'Migra A', 'mig-b', 'Migra B', '2026-12-10 08:00:00', '2026-12-10 09:00:00', 100, 'AsignacionAutomatica', 1, 'SA-1', 1, 2), "
            + "('IC-2', 1, 'mig-s0', 'mig-t', 'mig-a', 'Migra A', 'mig-b', 'Migra B', '2026-12-10 08:00:00', '2026-12-10 09:00:00', 100, 'SinAsiento', NULL, NULL, NULL, NULL)",
        "INSERT INTO hold_asiento (intento_id, orden, salida_id, numero_asiento, orden_embarque, orden_desembarque) VALUES ('IC-1', 1, 'SA-1', 1, 1, 2)",
        "INSERT INTO pago (pago_id, intento_id, importe_esperado, importe_pagado, moneda, estado, clave_creacion, creado_utc, actualizado_utc) VALUES "
            + "('PG-1', 'IC-2', 100, 100, 'UYU', 'Aprobado', '22222222-2222-2222-2222-222222222222', '2026-12-01 00:00:00', '2026-12-01 00:00:00')",
        "INSERT INTO tramo_pago (pago_id, intento_id, orden, importe) VALUES ('PG-1', 'IC-2', 1, 100)",
        "INSERT INTO compra (compra_id, intento_id, pago_id, importe_total, confirmado_utc) VALUES ('CO-1', 'IC-2', 'PG-1', 100, '2026-12-01 00:00:00')",
        "INSERT INTO compra_servicio (compra_servicio_id, compra_id, intento_id, pago_id, orden, importe) VALUES ('CS-1', 'CO-1', 'IC-2', 'PG-1', 1, 100)",
        "INSERT INTO ticket (ticket_id, compra_servicio_id, qr_opaco, emitido_utc) VALUES ('TI-1', 'CS-1', 'QRMIGRA', '2026-12-01 00:00:00')",
        "INSERT INTO agencia (agencia_id, nombre) VALUES ('mig-ag', 'Migra')",
        $"INSERT INTO venta_mostrador (compra_id, vendedor_id, agencia_id, medio_pago, clave_venta, huella) VALUES ('CO-1', 'US-1', 'mig-ag', 'Efectivo', '33333333-3333-3333-3333-333333333333', '{new string('A', 64)}')",
    })
        await Sql(sql);
}

// ---------------------------------------------------------------------------------------------------------------------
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
    var otro = await CrearCuentaAsync(RolIngreso.Pasajero, "otro");
    var cobrador = await CrearCuentaAsync(RolIngreso.Cobrador, "cobrador");
    var vendedor = await CrearCuentaAsync(RolIngreso.Vendedor, "vendedor");
    var colega = await CrearCuentaAsync(RolIngreso.Vendedor, "colega");
    var agencia = "ag-" + marca;
    await Sql($"INSERT INTO agencia (agencia_id, nombre) VALUES ('{agencia}', 'Parados {marca}')");
    await Sql($"INSERT INTO vendedor_agencia (usuario_id, agencia_id) VALUES ('{vendedor.Id}', '{agencia}'), ('{colega.Id}', '{agencia}')");

    using var api = await Api.IniciarAsync(conexion);
    var tAdmin = await api.IngresarAsync(admin.Correo, contrasena);
    var tPasajero = await api.IngresarAsync(pasajero.Correo, contrasena);
    var tOtro = await api.IngresarAsync(otro.Correo, contrasena);
    var tCobrador = await api.IngresarAsync(cobrador.Correo, contrasena);
    var tVendedor = await api.IngresarAsync(vendedor.Correo, contrasena);
    var tColega = await api.IngresarAsync(colega.Correo, contrasena);

    var uruguay = TimeZoneInfo.FindSystemTimeZoneById("America/Montevideo");
    var hoy = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, uruguay).Date;
    var dia = 20;
    DateTime Manana() => hoy.AddDays(dia++);

    static JsonElement? Nodo(string cuerpo, params string[] ruta)
    {
        try
        {
            var elemento = JsonDocument.Parse(cuerpo).RootElement;
            foreach (var nombre in ruta)
            {
                if (elemento.ValueKind == JsonValueKind.Array && int.TryParse(nombre, out var i) && i < elemento.GetArrayLength()) elemento = elemento[i];
                else if (elemento.ValueKind != JsonValueKind.Object || !elemento.TryGetProperty(nombre, out elemento)) return null;
            }
            return elemento;
        }
        catch (JsonException) { return null; }
    }
    static string? Campo(string cuerpo, params string[] ruta) =>
        Nodo(cuerpo, ruta) is not { } e ? null : e.ValueKind == JsonValueKind.String ? e.GetString() : e.GetRawText();

    Task<(int Estado, string Cuerpo)> Vender(string token, string[] servicios, decimal importe, bool? acepta = null, Guid? clave = null, int?[]? asientos = null)
    {
        var cuerpo = new Dictionary<string, object?>
        {
            ["claveVenta"] = clave ?? Guid.NewGuid(),
            ["tramos"] = servicios.Select((s, i) => new { orden = i + 1, servicioId = s, numeroAsiento = asientos?[i] }).ToArray(),
            ["importeEsperado"] = importe
        };
        if (acepta is not null) cuerpo["aceptaParados"] = acepta;
        return api.EnviarAsync(HttpMethod.Post, "/api/mostrador/ventas", token, cuerpo);
    }
    Task<(int Estado, string Cuerpo)> Reservar(string token, string[] servicios, bool? acepta = null, Guid? clave = null, int?[]? asientos = null)
    {
        var cuerpo = new Dictionary<string, object?> { ["tramos"] = servicios.Select((s, i) => new { orden = i + 1, servicioId = s, numeroAsiento = asientos?[i] }).ToArray() };
        if (acepta is not null) cuerpo["aceptaParados"] = acepta;
        if (clave is not null) cuerpo["claveCreacion"] = clave;
        return api.EnviarAsync(HttpMethod.Post, "/api/intentos-compra", token, cuerpo);
    }
    Task<(int Estado, string Cuerpo)> Maximo(string? token, string vehiculo, object? cuerpo) =>
        api.EnviarAsync(HttpMethod.Put, $"/api/administracion/salidas/vehiculos/{vehiculo}/maximo-parados", token, cuerpo);
    async Task FijarMaximo(string vehiculo, int maximo)
    {
        var r = await Maximo(tAdmin, vehiculo, new { maximoParados = maximo });
        Comprobar($"preparación: máximo de {vehiculo} en {maximo}", r.Estado == 200 && Campo(r.Cuerpo, "maximoParados") == maximo.ToString(), $"{r.Estado} {r.Cuerpo}");
    }
    async Task<string> Itinerarios(Viaje v, string origen, string destino) =>
        (await api.EnviarAsync(HttpMethod.Get, $"/api/itinerarios?origenId={origen}&destinoId={destino}&fecha={v.Fecha:yyyy-MM-dd}", null)).Cuerpo;
    async Task<string?> Disponibilidad(Viaje v, string servicio, int origen, int destino)
    {
        var cuerpo = await Itinerarios(v, v.Paradas[origen - 1], v.Paradas[destino - 1]);
        foreach (var itinerario in JsonDocument.Parse(cuerpo).RootElement.EnumerateArray())
        {
            var tramos = itinerario.GetProperty("tramos");
            if (tramos.GetArrayLength() == 1 && tramos[0].GetProperty("servicioId").GetString() == servicio)
                return tramos[0].TryGetProperty("disponibilidad", out var d) ? d.GetString() : "conAsientos";
        }
        return "sin itinerario";
    }

    const string Conteos = "SELECT CONCAT('a ', (SELECT COUNT(*) FROM intento_compra), ' ', (SELECT COUNT(*) FROM tramo_intento_compra), ' ', "
        + "(SELECT COUNT(*) FROM hold_asiento), ' ', (SELECT COUNT(*) FROM pago), ' ', (SELECT COUNT(*) FROM tramo_pago), ' ', (SELECT COUNT(*) FROM compra), ' ', "
        + "(SELECT COUNT(*) FROM compra_servicio), ' ', (SELECT COUNT(*) FROM ticket), ' ', (SELECT COUNT(*) FROM venta_mostrador), ' ', (SELECT COUNT(*) FROM auditoria_administrativa), ' ', "
        + "(SELECT COUNT(*) FROM correo_saliente)) UNION ALL SELECT CONCAT(prefijo, ultimo) FROM contador_entidad ORDER BY 1";
    Task<string> Foto() => Texto(Conteos);
    bool RequiereParado((int Estado, string Cuerpo) r, params (int Orden, string Servicio)[] tramos)
    {
        if (r.Estado != 409 || Campo(r.Cuerpo, "codigo") != "requiereViajarParado" || string.IsNullOrEmpty(Campo(r.Cuerpo, "mensaje"))) return false;
        var lista = Nodo(r.Cuerpo, "tramos");
        return lista is { ValueKind: JsonValueKind.Array } l && l.GetArrayLength() == tramos.Length && tramos.Select((t, i) =>
            l[i].GetProperty("orden").GetInt32() == t.Orden && l[i].GetProperty("servicioId").GetString() == t.Servicio
            && !string.IsNullOrEmpty(l[i].GetProperty("origenNombre").GetString()) && !string.IsNullOrEmpty(l[i].GetProperty("destinoNombre").GetString())).All(x => x);
    }
    bool Parado((int Estado, string Cuerpo) r, int tramo = 0) =>
        r.Estado == 201 && Campo(r.Cuerpo, "tickets", tramo.ToString(), "parado") == "true" && Campo(r.Cuerpo, "tickets", tramo.ToString(), "numeroAsiento") == "null";
    bool Sentado((int Estado, string Cuerpo) r, int tramo = 0) =>
        r.Estado == 201 && Campo(r.Cuerpo, "tickets", tramo.ToString(), "parado") is null && int.TryParse(Campo(r.Cuerpo, "tickets", tramo.ToString(), "numeroAsiento"), out _);
    string Estados(IEnumerable<(int Estado, string Cuerpo)> r) => string.Join(",", r.Select(x => x.Estado));
    Task<long> Parados(Viaje v) => Escalar("SELECT COUNT(*) FROM ticket t JOIN compra_servicio cs ON cs.compra_servicio_id = t.compra_servicio_id "
        + $"JOIN tramo_intento_compra ti ON ti.intento_id = cs.intento_id AND ti.orden = cs.orden WHERE ti.salida_id = '{v.SalidaId}' AND ti.parado = 1");
    async Task Asignar(string servicio)
    {
        await using var db = Contexto();
        db.AsignacionesCobrador.Add(new AsignacionCobrador { UsuarioId = cobrador.Id, ServicioId = servicio });
        await db.SaveChangesAsync();
    }
    Task Vencer(string intento) => Sql($"UPDATE intento_compra SET creado_utc = UTC_TIMESTAMP(6) - INTERVAL 1 HOUR, hold_vence_utc = UTC_TIMESTAMP(6) - INTERVAL 1 SECOND WHERE intento_id = '{intento}'");
    Task Revivir(string intento) => Sql($"UPDATE intento_compra SET hold_vence_utc = UTC_TIMESTAMP(6) + INTERVAL 10 MINUTE WHERE intento_id = '{intento}'");

    // ---------- Máximo por modelo: autorización, validación y auditoría ----------
    var vehiculos = await api.EnviarAsync(HttpMethod.Get, "/api/administracion/salidas/vehiculos", tAdmin);
    Comprobar("el máximo de parados arranca en 0 en los cuatro modelos",
        Enumerable.Range(0, 4).All(i => Campo(vehiculos.Cuerpo, i.ToString(), "maximoParados") == "0"), vehiculos.Cuerpo);
    var antes = await Foto();
    async Task<string> Maximos()
    {
        try { return await Texto("SELECT vehiculo_id, maximo_parados FROM vehiculo ORDER BY 1"); }
        catch (Exception) { return "sin columna"; }
    }
    var maximosIniciales = await Maximos();
    var anonimo = await Maximo(null, "VE-22", new { maximoParados = 3 });
    Comprobar("401 sin sesión al cambiar el máximo, sin cambios", anonimo.Estado == 401 && await Foto() == antes && await Maximos() == maximosIniciales, $"{anonimo.Estado}");
    foreach (var (nombre, token) in new[] { ("pasajero", tPasajero), ("cobrador", tCobrador), ("vendedor", tVendedor) })
    {
        var r = await Maximo(token, "VE-22", new { maximoParados = 3 });
        Comprobar($"403 {nombre} al cambiar el máximo, sin cambios", r.Estado == 403 && await Foto() == antes && await Maximos() == maximosIniciales, $"{r.Estado}");
    }
    foreach (var (caso, cuerpo) in new (string, object)[]
    {
        ("negativo", new { maximoParados = -1 }), ("mayor que 50", new { maximoParados = 51 }), ("decimal", new { maximoParados = 1.5 }),
        ("texto", new { maximoParados = "tres" }), ("ausente", new { }), ("nulo", new { maximoParados = (int?)null })
    })
    {
        var r = await Maximo(tAdmin, "VE-22", cuerpo);
        Comprobar($"máximo {caso}: 400 sin cambios", r.Estado == 400 && await Foto() == antes && await Maximos() == maximosIniciales, $"{r.Estado} {r.Cuerpo}");
    }
    var sinModelo = await Maximo(tAdmin, "VE-99", new { maximoParados = 3 });
    Comprobar("un modelo inexistente responde 404 sin cambios", sinModelo.Estado == 404 && await Foto() == antes, $"{sinModelo.Estado}");
    const string Auditorias = "SELECT actor_usuario_id, accion, recurso, identificador_publico_objetivo, detalle_seguro, fecha_utc > UTC_TIMESTAMP() - INTERVAL 5 MINUTE "
        + "FROM auditoria_administrativa WHERE recurso = 'vehiculo' ORDER BY auditoria_id";
    await FijarMaximo("VE-22", 50);
    await FijarMaximo("VE-22", 3);
    var auditado = await Texto(Auditorias);
    Comprobar("cada cambio queda auditado con actor y fecha",
        auditado == $"{admin.Id}|actualizar|vehiculo|VE-22|Máximo de parados: 0 a 50|1|\n{admin.Id}|actualizar|vehiculo|VE-22|Máximo de parados: 50 a 3|1|\n", auditado);
    await FijarMaximo("VE-22", 3);
    Comprobar("repetir el mismo máximo no agrega auditoría", await Texto(Auditorias) == auditado);
    await Sql("ALTER TABLE auditoria_administrativa ADD CONSTRAINT ck_falla_prueba CHECK (detalle_seguro <> 'Máximo de parados: 3 a 7')");
    var fallida = await Maximo(tAdmin, "VE-22", new { maximoParados = 7 });
    await Sql("ALTER TABLE auditoria_administrativa DROP CONSTRAINT ck_falla_prueba");
    Comprobar("si la auditoría falla, el máximo no cambia",
        fallida.Estado >= 400 && await Escalar("SELECT maximo_parados FROM vehiculo WHERE vehiculo_id = 'VE-22'") == 3 && await Texto(Auditorias) == auditado, $"{fallida.Estado}");
    var cruzados = await Task.WhenAll(Enumerable.Range(1, 6).Select(n => Maximo(tAdmin, "VE-42", new { maximoParados = n })));
    var cadena = (await Texto("SELECT detalle_seguro FROM auditoria_administrativa WHERE identificador_publico_objetivo = 'VE-42' ORDER BY auditoria_id"))
        .Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(f => f.TrimEnd('|').Split(": ")[1].Split(" a ")).ToList();
    Comprobar("cambios simultáneos del máximo se serializan: la auditoría encadena cada valor anterior",
        cruzados.All(r => r.Estado == 200) && cadena.Count == 6 && cadena[0][0] == "0" && cadena.Zip(cadena.Skip(1)).All(p => p.First[1] == p.Second[0])
        && await Escalar("SELECT maximo_parados FROM vehiculo WHERE vehiculo_id = 'VE-42'") == int.Parse(cadena[^1][1]), Estados(cruzados));

    // ---------- Máximo 0: todo sigue como antes ----------
    var cero = await CrearViajeAsync(Manana(), 1, "VE-28");
    Comprobar("preparación: se vende el único asiento", Sentado(await Vender(tVendedor, [cero.S14], 450m)));
    antes = await Foto();
    var sinParados = await Reservar(tPasajero, [cero.S14], true);
    var sinParadosMostrador = await Vender(tVendedor, [cero.S14], 450m, true);
    Comprobar("con máximo 0 no se venden parados aunque se acepte, con las respuestas de siempre",
        sinParados.Estado == 409 && sinParados.Cuerpo == "No se pudo reservar un asiento para el itinerario solicitado."
        && sinParadosMostrador.Estado == 409 && Campo(sinParadosMostrador.Cuerpo, "codigo") == "asientoNoDisponible" && await Foto() == antes,
        $"{sinParados.Estado} {sinParados.Cuerpo} {sinParadosMostrador.Cuerpo}");
    Comprobar("sin asientos ni parados la búsqueda informa completo", await Disponibilidad(cero, cero.S14, 1, 4) == "completo");

    // ---------- Aceptación ----------
    await FijarMaximo("VE-22", 1);
    var basico = await CrearViajeAsync(Manana(), 1, "VE-22");
    var libre = await Itinerarios(basico, basico.Paradas[0], basico.Paradas[3]);
    Comprobar("con asientos libres la búsqueda no agrega claves", libre.Contains(basico.S14) && !libre.Contains("disponibilidad") && !libre.Contains("parado"), libre);
    var conLibre = await Vender(tVendedor, [basico.S12], 100m, true);
    Comprobar("mientras un asiento cubre el tramo, aceptar parados vende asiento", Sentado(conLibre), $"{conLibre.Estado} {conLibre.Cuerpo}");
    var sentadoBasico = await Vender(tVendedor, [basico.S23], 200m);
    Comprobar("preparación: queda vendido el asiento en P2-P3", Sentado(sentadoBasico));
    Comprobar("la búsqueda informa que solo quedan lugares parados", await Disponibilidad(basico, basico.S14, 1, 4) == "soloParados");
    Comprobar("el tramo con el asiento libre sigue sin clave de disponibilidad", await Disponibilidad(basico, basico.S34, 3, 4) == "conAsientos");
    antes = await Foto();
    api.OlvidarLlamadas();
    var sinAceptar = await Reservar(tPasajero, [basico.S13]);
    var conFalso = await Reservar(tPasajero, [basico.S13], false);
    Comprobar("sin aceptación la reserva web se rechaza nombrando el tramo parado, sin escribir ni llamar al proveedor",
        RequiereParado(sinAceptar, (1, basico.S13)) && RequiereParado(conFalso, (1, basico.S13)) && await Foto() == antes && api.LlamadasExternas == 0,
        $"{sinAceptar.Estado} {sinAceptar.Cuerpo}");
    var mostradorSinAceptar = await Vender(tVendedor, [basico.S13], 300m);
    Comprobar("sin aceptación el mostrador rechaza nombrando el tramo parado, sin cambios",
        RequiereParado(mostradorSinAceptar, (1, basico.S13)) && await Foto() == antes, $"{mostradorSinAceptar.Estado} {mostradorSinAceptar.Cuerpo}");
    var elegido = await Reservar(tPasajero, [basico.S13], true, null, [1]);
    var elegidoMostrador = await Vender(tVendedor, [basico.S13], 300m, true, null, [1]);
    Comprobar("un asiento pedido y ocupado nunca se convierte en parado",
        elegido.Estado == 409 && Campo(elegidoMostrador.Cuerpo, "codigo") == "asientoNoDisponible" && elegidoMostrador.Estado == 409 && await Foto() == antes,
        $"{elegido.Estado} {elegido.Cuerpo} {elegidoMostrador.Cuerpo}");
    var parada = await Vender(tVendedor, [basico.S13], 300m, true);
    Comprobar("con aceptación se vende parado a la tarifa del tramo, con QR",
        Parado(parada) && Campo(parada.Cuerpo, "importeTotal") is "300" or "300.0" or "300.00" && Campo(parada.Cuerpo, "tickets", "0", "qrOpaco")!.Length == 64
        && Campo(parada.Cuerpo, "tickets", "0", "politicaAsiento") == "asignacionAutomatica", $"{parada.Estado} {parada.Cuerpo}");
    var detalle = await api.EnviarAsync(HttpMethod.Get, "/api/mostrador/ventas/" + Campo(parada.Cuerpo, "ventaId"), tVendedor);
    Comprobar("la consulta de la venta informa que va parado", Campo(detalle.Cuerpo, "tickets", "0", "parado") == "true", detalle.Cuerpo);
    Comprobar("con el máximo alcanzado la búsqueda informa completo", await Disponibilidad(basico, basico.S13, 1, 3) == "completo");
    await Asignar(basico.S13);
    var qr = Campo(parada.Cuerpo, "tickets", "0", "qrOpaco")!;
    var validacion = await api.EnviarAsync(HttpMethod.Post, "/api/validaciones-ticket", tCobrador, new { qrOpaco = qr, servicioId = basico.S13 });
    var segunda = await api.EnviarAsync(HttpMethod.Post, "/api/validaciones-ticket", tCobrador, new { qrOpaco = qr, servicioId = basico.S13 });
    Comprobar("la validación informa que va parado y el QR es de un solo uso",
        Campo(validacion.Cuerpo, "resultado") == "valido" && Campo(validacion.Cuerpo, "ticket", "parado") == "true"
        && Campo(segunda.Cuerpo, "resultado") == "yaUtilizado", $"{validacion.Cuerpo} {segunda.Cuerpo}");
    await Asignar(basico.S23);
    var sentadoValidado = await api.EnviarAsync(HttpMethod.Post, "/api/validaciones-ticket", tCobrador,
        new { qrOpaco = Campo(sentadoBasico.Cuerpo, "tickets", "0", "qrOpaco"), servicioId = basico.S23 });
    Comprobar("la validación de un ticket sentado no cambia",
        Campo(sentadoValidado.Cuerpo, "resultado") == "valido" && Campo(sentadoValidado.Cuerpo, "ticket", "parado") is null, sentadoValidado.Cuerpo);

    // ---------- Límite por segmento ----------
    var adyacentes = await CrearViajeAsync(Manana(), 1, "VE-22");
    await Vender(tVendedor, [adyacentes.S14], 450m);
    var a12 = await Vender(tVendedor, [adyacentes.S12], 100m, true);
    var a23 = await Vender(tVendedor, [adyacentes.S23], 200m, true);
    var a34 = await Vender(tVendedor, [adyacentes.S34], 150m, true);
    Comprobar("tramos adyacentes no se descuentan entre sí: con máximo 1 van tres parados", Parado(a12) && Parado(a23) && Parado(a34), $"{a12.Estado} {a23.Estado} {a34.Estado}");
    antes = await Foto();
    var a13 = await Vender(tVendedor, [adyacentes.S13], 300m, true);
    var a14 = await Reservar(tPasajero, [adyacentes.S14], true);
    Comprobar("un tramo que contiene segmentos llenos se rechaza", a13.Estado == 409 && a14.Estado == 409 && await Foto() == antes, $"{a13.Estado} {a14.Estado}");

    var contenidos = await CrearViajeAsync(Manana(), 1, "VE-22");
    await Vender(tVendedor, [contenidos.S14], 450m);
    Comprobar("preparación: un parado en P2-P3", Parado(await Vender(tVendedor, [contenidos.S23], 200m, true)));
    antes = await Foto();
    var c14 = await Vender(tVendedor, [contenidos.S14], 450m, true);
    var c13 = await Vender(tVendedor, [contenidos.S13], 300m, true);
    var c24 = await Vender(tVendedor, [contenidos.S24], 350m, true);
    Comprobar("tramos que contienen o se superponen con un segmento lleno se rechazan",
        c14.Estado == 409 && c13.Estado == 409 && c24.Estado == 409 && await Foto() == antes, $"{c14.Estado} {c13.Estado} {c24.Estado}");
    var c12 = await Vender(tVendedor, [contenidos.S12], 100m, true);
    Comprobar("el tramo adyacente al segmento lleno se vende", Parado(c12), $"{c12.Estado} {c12.Cuerpo}");

    await FijarMaximo("VE-22", 2);
    var pico = await CrearViajeAsync(Manana(), 1, "VE-22");
    await Vender(tVendedor, [pico.S14], 450m);
    Comprobar("preparación: parados en P1-P2 y P3-P4", Parado(await Vender(tVendedor, [pico.S12], 100m, true)) && Parado(await Vender(tVendedor, [pico.S34], 150m, true)));
    var largo = await Vender(tVendedor, [pico.S14], 450m, true);
    Comprobar("se cuenta el pico por segmento y no las ventas que se superponen", Parado(largo), $"{largo.Estado} {largo.Cuerpo}");
    var lleno = await Vender(tVendedor, [pico.S14], 450m, true);
    var medio = await Vender(tVendedor, [pico.S23], 200m, true);
    Comprobar("alcanzado el pico en un segmento se rechaza y el segmento con lugar se vende", lleno.Estado == 409 && Parado(medio), $"{lleno.Estado} {medio.Estado}");

    var fragmentado = await CrearViajeAsync(Manana(), 2, "VE-22");
    Comprobar("preparación: cada asiento ocupado en un segmento distinto",
        Sentado(await Vender(tVendedor, [fragmentado.S12], 100m, null, null, [1])) && Sentado(await Vender(tVendedor, [fragmentado.S23], 200m, null, null, [2])));
    antes = await Foto();
    var partido = await Vender(tVendedor, [fragmentado.S13], 300m);
    Comprobar("si ningún asiento cubre todo el tramo, se ofrece ir parado", RequiereParado(partido, (1, fragmentado.S13)) && await Foto() == antes, $"{partido.Estado} {partido.Cuerpo}");
    Comprobar("y con aceptación va parado", Parado(await Vender(tVendedor, [fragmentado.S13], 300m, true)));

    // ---------- Varios tramos ----------
    var varios = await CrearViajeAsync(Manana(), 1, "VE-22");
    await Vender(tVendedor, [varios.S23], 200m);
    antes = await Foto();
    var unParado = await Reservar(tPasajero, [varios.S12, varios.S23]);
    Comprobar("con varios tramos solo se nombra el que va parado", RequiereParado(unParado, (2, varios.S23)) && await Foto() == antes, $"{unParado.Estado} {unParado.Cuerpo}");
    var mixta = await Vender(tVendedor, [varios.S12, varios.S23], 300m, true);
    Comprobar("una venta mixta emite un tramo sentado y otro parado", Sentado(mixta) && Campo(mixta.Cuerpo, "tickets", "1", "parado") == "true", $"{mixta.Estado} {mixta.Cuerpo}");
    var conSinAsiento = await Vender(tVendedor, [varios.S23, varios.S34], 350m);
    Comprobar("un tramo parado con otro libre también exige aceptación", RequiereParado(conSinAsiento, (1, varios.S23)), $"{conSinAsiento.Estado} {conSinAsiento.Cuerpo}");

    // ---------- Reserva web, vencimiento, cancelación y asiento liberado ----------
    await FijarMaximo("VE-22", 1);
    var liberar = await CrearViajeAsync(Manana(), 1, "VE-22");
    var conAsiento = await Reservar(tPasajero, [liberar.S13]);
    var reservaParada = await Reservar(tOtro, [liberar.S13], true);
    var idSentado = Campo(conAsiento.Cuerpo, "intentoId") ?? "sin";
    var idParado = Campo(reservaParada.Cuerpo, "intentoId") ?? "sin";
    Comprobar("la reserva web parada se crea (201) y la respuesta nombra el tramo parado",
        reservaParada.Estado == 201 && Campo(reservaParada.Cuerpo, "itinerario", "tramos", "0", "parado") == "true"
        && Campo(conAsiento.Cuerpo, "itinerario", "tramos", "0", "parado") is null, $"{reservaParada.Estado} {reservaParada.Cuerpo}");
    var releida = await api.EnviarAsync(HttpMethod.Get, "/api/intentos-compra/" + idParado, tOtro);
    var cotizacion = await api.EnviarAsync(HttpMethod.Get, $"/api/intentos-compra/{idParado}/cotizacion", tOtro);
    Comprobar("la consulta y la cotización del intento siguen informando que va parado, a la misma tarifa",
        Campo(releida.Cuerpo, "itinerario", "tramos", "0", "parado") == "true" && Campo(cotizacion.Cuerpo, "cotizacionActual", "tramos", "0", "parado") == "true"
        && Campo(cotizacion.Cuerpo, "cambioPrecio") == "false" && Campo(cotizacion.Cuerpo, "cotizacionActual", "precioTotal") is "300" or "300.0" or "300.00",
        $"{releida.Cuerpo} {cotizacion.Cuerpo}");
    var tope = await Vender(tVendedor, [liberar.S13], 300m, true);
    Comprobar("la reserva parada vigente cuenta: el mostrador no vende el mismo lugar", tope.Estado == 409 && Campo(tope.Cuerpo, "codigo") == "asientoNoDisponible", $"{tope.Estado} {tope.Cuerpo}");
    var cancelado = await api.EnviarAsync(HttpMethod.Post, $"/api/intentos-compra/{idParado}/cancelacion", tOtro);
    var trasCancelar = await Reservar(tOtro, [liberar.S13], true);
    Comprobar("cancelar libera el lugar parado", cancelado.Estado == 204 && trasCancelar.Estado == 201, $"{cancelado.Estado} {trasCancelar.Estado}");
    await Vencer(Campo(trasCancelar.Cuerpo, "intentoId") ?? "sin");
    var trasVencer = await Vender(tVendedor, [liberar.S13], 300m, true);
    Comprobar("vencer libera el lugar parado", Parado(trasVencer), $"{trasVencer.Estado} {trasVencer.Cuerpo}");
    await api.EnviarAsync(HttpMethod.Post, $"/api/intentos-compra/{idSentado}/cancelacion", tPasajero);
    var liberado = await Vender(tVendedor, [liberar.S13], 300m, true);
    Comprobar("un asiento que se libera vuelve a la venta", Sentado(liberado), $"{liberado.Estado} {liberado.Cuerpo}");
    Comprobar("y el pasaje parado no cambia ni recibe asiento", await Escalar(
        $"SELECT COUNT(*) FROM tramo_intento_compra WHERE salida_id = '{liberar.SalidaId}' AND parado = 1 AND numero_asiento IS NULL AND intento_id IN (SELECT intento_id FROM compra)") == 1);

    // ---------- Compra web confirmada: ticket, Mis compras, correo y devolución ----------
    var web = await CrearViajeAsync(Manana(), 1, "VE-22");
    await Vender(tVendedor, [web.S13], 300m);
    var reservaWeb = await Reservar(tPasajero, [web.S13], true);
    var idWeb = Campo(reservaWeb.Cuerpo, "intentoId") ?? "sin";
    var pagoWeb = await PrepararPagoAsync(idWeb);
    var confirmada = await ConfirmarWebAsync(pasajero.Publico, pagoWeb);
    Comprobar("el pago de una reserva parada confirma la compra", confirmada.Compra is not null && !confirmada.RequiereDevolucion, $"{confirmada.RequiereDevolucion}");
    var tickets = await api.EnviarAsync(HttpMethod.Get, "/api/tickets", tPasajero);
    var compras = await api.EnviarAsync(HttpMethod.Get, "/api/compras", tPasajero);
    var sincronizado = await api.EnviarAsync(HttpMethod.Get, $"/api/intentos-compra/{idWeb}", tPasajero);
    Comprobar("Mis tickets y Mis compras informan que va parado",
        tickets.Cuerpo.Contains("\"parado\":true") && compras.Cuerpo.Contains("\"parado\":true") && sincronizado.Cuerpo.Contains("\"parado\":true"), $"{tickets.Cuerpo} {compras.Cuerpo}");
    var correo = await Texto($"SELECT cuerpo FROM correo_saliente WHERE pago_id = '{pagoWeb}'");
    Comprobar("el correo de la compra dice «Va parado»", correo.Contains("Va parado") && !correo.Contains("Sin asiento asignado"), correo);
    await Sql($"UPDATE pago SET estado = 'Devuelto' WHERE pago_id = '{pagoWeb}'");
    antes = await Foto();
    var devuelto = await Vender(tVendedor, [web.S13], 300m, true);
    Comprobar("un ticket parado devuelto sigue ocupando su lugar, como un asiento", devuelto.Estado == 409 && await Foto() == antes, $"{devuelto.Estado}");

    // ---------- Confirmación: vuelve a comprobar el límite ----------
    var doble = await CrearViajeAsync(Manana(), 1, "VE-22");
    await Vender(tVendedor, [doble.S13], 300m);
    var r1 = Campo((await Reservar(tPasajero, [doble.S13], true)).Cuerpo, "intentoId") ?? "sin";
    await Vencer(r1);
    var r2 = Campo((await Reservar(tOtro, [doble.S13], true)).Cuerpo, "intentoId") ?? "sin";
    await Revivir(r1);
    var p1 = await PrepararPagoAsync(r1);
    var p2 = await PrepararPagoAsync(r2);
    var ambas = await Task.WhenAll(ConfirmarWebAsync(pasajero.Publico, p1), ConfirmarWebAsync(otro.Publico, p2));
    Comprobar("dos confirmaciones simultáneas del último lugar parado: una compra y una devolución pendiente sin ticket",
        ambas.Count(c => c.Compra is not null) == 1 && ambas.Count(c => c.Compra is null && c.RequiereDevolucion) == 1 && await Parados(doble) == 1
        && await Escalar($"SELECT COUNT(*) FROM pago WHERE pago_id IN ('{p1}', '{p2}') AND estado = 'DevolucionPendiente'") == 1, $"parados {await Parados(doble)}");

    var tardia = await CrearViajeAsync(Manana(), 1, "VE-22");
    await Vender(tVendedor, [tardia.S13], 300m);
    var vencida = Campo((await Reservar(tPasajero, [tardia.S13], true)).Cuerpo, "intentoId") ?? "sin";
    var pagoVencido = await PrepararPagoAsync(vencida);
    await Vencer(vencida);
    var ocupado = await Vender(tVendedor, [tardia.S13], 300m, true);
    var tarde = await ConfirmarWebAsync(pasajero.Publico, pagoVencido);
    Comprobar("vencida la reserva parada, el mostrador vende y el pago tardío queda para devolución",
        Parado(ocupado) && tarde.RequiereDevolucion && tarde.Compra is null && await Parados(tardia) == 1, $"{ocupado.Estado} {tarde.RequiereDevolucion}");

    // ---------- Bajar el máximo ----------
    await FijarMaximo("VE-22", 2);
    var bajar = await CrearViajeAsync(Manana(), 1, "VE-22");
    await Vender(tVendedor, [bajar.S14], 450m);
    var vendido = await Vender(tVendedor, [bajar.S12], 100m, true);
    var vigente = Campo((await Reservar(tPasajero, [bajar.S12], true)).Cuerpo, "intentoId") ?? "sin";
    var pagoVigente = await PrepararPagoAsync(vigente);
    await FijarMaximo("VE-22", 0);
    var pagada = await ConfirmarWebAsync(pasajero.Publico, pagoVigente);
    Comprobar("bajado el máximo, la reserva vigente se paga y emite", pagada.Compra is not null && !pagada.RequiereDevolucion, $"{pagada.RequiereDevolucion}");
    await Asignar(bajar.S12);
    var sigueValido = await api.EnviarAsync(HttpMethod.Post, "/api/validaciones-ticket", tCobrador,
        new { qrOpaco = Campo(vendido.Cuerpo, "tickets", "0", "qrOpaco"), servicioId = bajar.S12 });
    Comprobar("los tickets ya emitidos siguen válidos", Campo(sigueValido.Cuerpo, "resultado") == "valido", sigueValido.Cuerpo);
    antes = await Foto();
    var yaNo = await Vender(tVendedor, [bajar.S12], 100m, true);
    Comprobar("no se vende otro parado en un segmento que alcanza el máximo", yaNo.Estado == 409 && await Foto() == antes, $"{yaNo.Estado}");
    await FijarMaximo("VE-22", 1);
    var otroSegmento = await Vender(tVendedor, [bajar.S34], 150m, true);
    var mismoSegmento = await Vender(tVendedor, [bajar.S12], 100m, true);
    Comprobar("los segmentos bajo el máximo nuevo se venden y los que lo alcanzan no", Parado(otroSegmento) && mismoSegmento.Estado == 409, $"{otroSegmento.Estado} {mismoSegmento.Estado}");

    // ---------- Límites con que se reservó: ninguna reserva vigente termina en devolución ----------
    async Task<bool> SePagaAsync(string intento)
    {
        var r = await ConfirmarWebAsync(pasajero.Publico, await PrepararPagoAsync(intento));
        return r.Compra is not null && !r.RequiereDevolucion;
    }
    async Task<string> IntentoAsync(string servicio) => Campo((await Reservar(tPasajero, [servicio], true)).Cuerpo, "intentoId") ?? "sin";
    // El único límite que cubre a la reserva es el propio: lo demás se vendió con uno menor.
    await FijarMaximo("VE-22", 1);
    var propio = await CrearViajeAsync(Manana(), 1, "VE-22");
    await Vender(tVendedor, [propio.S13], 300m);
    Comprobar("preparación: un parado vendido con máximo 1", Parado(await Vender(tVendedor, [propio.S13], 300m, true)));
    await FijarMaximo("VE-22", 2);
    var conPropio = await IntentoAsync(propio.S13);
    await FijarMaximo("VE-22", 0);
    Comprobar("subido y bajado el máximo, la reserva vigente se paga por su propio límite", await SePagaAsync(conPropio) && await Parados(propio) == 2);
    // El que la cubre es el de otra venta posterior, hecha con un máximo mayor.
    await FijarMaximo("VE-22", 1);
    var ajeno = await CrearViajeAsync(Manana(), 1, "VE-22");
    await Vender(tVendedor, [ajeno.S13], 300m);
    var conMenor = await IntentoAsync(ajeno.S13);
    await FijarMaximo("VE-22", 2);
    Comprobar("preparación: otro parado vendido con máximo 2", Parado(await Vender(tVendedor, [ajeno.S13], 300m, true)));
    await FijarMaximo("VE-22", 0);
    Comprobar("una venta posterior con un máximo mayor no deja sin lugar a la reserva vigente", await SePagaAsync(conMenor) && await Parados(ajeno) == 2);
    // Lo mismo con la capacidad de un viaje sin asientos numerados.
    var cupoAjeno = await CrearViajeAsync(Manana(), 1, "VE-22", capacidad: 1);
    var cupoMenor = await IntentoAsync(cupoAjeno.X45);
    await Sql($"UPDATE servicio SET capacidad = 2 WHERE servicio_id = '{cupoAjeno.X45}'");
    var cupoMayor = await Vender(tVendedor, [cupoAjeno.X45], 50m);
    await Sql($"UPDATE servicio SET capacidad = 1 WHERE servicio_id = '{cupoAjeno.X45}'");
    Comprobar("una venta posterior con más capacidad no deja sin cupo a la reserva vigente", cupoMayor.Estado == 201 && await SePagaAsync(cupoMenor));
    // Reservas de la API de 358279a: sin límite guardado y sin control de capacidad.
    var previas = await CrearViajeAsync(Manana(), 1, "VE-22", capacidad: 2);
    var previa1 = await IntentoAsync(previas.X45);
    var previa2 = await IntentoAsync(previas.X45);
    await Sql($"UPDATE tramo_intento_compra SET limite_reservado = NULL WHERE servicio_id = '{previas.X45}'");
    await Sql($"UPDATE servicio SET capacidad = 1 WHERE servicio_id = '{previas.X45}'");
    Comprobar("las reservas anteriores sin límite se pagan aunque excedan la capacidad", await SePagaAsync(previa1) && await SePagaAsync(previa2));
    // La búsqueda cuenta la reserva vigente del cupo y deja de contarla al vencer.
    var cupoBuscado = await CrearViajeAsync(Manana(), 1, "VE-22", capacidad: 1);
    var retenido = await IntentoAsync(cupoBuscado.X45);
    var conReserva = await Disponibilidad(cupoBuscado, cupoBuscado.X45, 4, 5);
    await Vencer(retenido);
    Comprobar("la búsqueda informa completo con el cupo reservado y lo libera al vencer",
        conReserva == "completo" && await Disponibilidad(cupoBuscado, cupoBuscado.X45, 4, 5) == "conAsientos", conReserva);

    // ---------- Cambio de vehículo ----------
    await FijarMaximo("VE-22", 2);
    await FijarMaximo("VE-28", 0);
    var cambio = await CrearViajeAsync(Manana(), 22, "VE-22");
    var llenos = 0;
    for (var n = 1; n <= 22; n++) if ((await Vender(tVendedor, [cambio.S14], 450m)).Estado == 201) llenos++;
    var antesDelCambio = await Vender(tVendedor, [cambio.S14], 450m, true);
    var enCurso = Campo((await Reservar(tPasajero, [cambio.S14], true)).Cuerpo, "intentoId") ?? "sin";
    var pagoEnCurso = await PrepararPagoAsync(enCurso);
    var reasignado = await api.EnviarAsync(HttpMethod.Put, $"/api/administracion/salidas/{cambio.SalidaId}/vehiculo", tAdmin, new { vehiculoId = "VE-28" });
    Comprobar("preparación: salida llena con dos parados y cambiada a otro vehículo", llenos == 22 && Parado(antesDelCambio) && reasignado.Estado == 200, $"{llenos} {antesDelCambio.Estado} {reasignado.Estado} {reasignado.Cuerpo}");
    var cambiada = await ConfirmarWebAsync(pasajero.Publico, pagoEnCurso);
    Comprobar("tras cambiar el vehículo la reserva parada vigente se paga", cambiada.Compra is not null && await Parados(cambio) == 2, $"{cambiada.RequiereDevolucion}");
    var nuevos = 0;
    for (var n = 1; n <= 6; n++) if (Sentado(await Vender(tVendedor, [cambio.S14], 450m, true))) nuevos++;
    antes = await Foto();
    var sinLugar = await Vender(tVendedor, [cambio.S14], 450m, true);
    Comprobar("los asientos nuevos se venden y no hay parados con el máximo del vehículo nuevo", nuevos == 6 && sinLugar.Estado == 409 && await Foto() == antes, $"{nuevos} {sinLugar.Estado}");

    // ---------- Viajes sin asientos numerados y sin salida: capacidad ----------
    await FijarMaximo("VE-22", 5);
    var cupo = await CrearViajeAsync(Manana(), 4, "VE-22", capacidad: 1);
    Comprobar("con cupo la búsqueda no agrega claves", await Disponibilidad(cupo, cupo.X45, 4, 5) == "conAsientos");
    var unico = await Vender(tVendedor, [cupo.X45], 50m);
    Comprobar("se vende hasta la capacidad, sin asiento ni parado", unico.Estado == 201 && Campo(unico.Cuerpo, "tickets", "0", "parado") is null, $"{unico.Estado}");
    Comprobar("agotada la capacidad la búsqueda informa completo", await Disponibilidad(cupo, cupo.X45, 4, 5) == "completo");
    antes = await Foto();
    var excedidoWeb = await Reservar(tPasajero, [cupo.X45], true);
    var excedido = await Vender(tVendedor, [cupo.X45], 50m, true);
    Comprobar("sobre la capacidad no se reserva ni se vende, sin parados", excedidoWeb.Estado == 409 && excedido.Estado == 409
        && Campo(excedido.Cuerpo, "codigo") == "asientoNoDisponible" && await Foto() == antes, $"{excedidoWeb.Estado} {excedido.Estado}");
    await Sql($"UPDATE servicio SET capacidad = 0 WHERE servicio_id = '{cupo.X45}'");
    var sobrevendido = await Vender(tVendedor, [cupo.X45], 50m);
    Comprobar("un viaje ya sobrevendido no vende más", sobrevendido.Estado == 409, $"{sobrevendido.Estado}");

    var reservas = await CrearViajeAsync(Manana(), 4, "VE-22", capacidad: 1);
    var holdCupo = await Reservar(tPasajero, [reservas.X45]);
    var idCupo = Campo(holdCupo.Cuerpo, "intentoId") ?? "sin";
    var contraReserva = await Vender(tVendedor, [reservas.X45], 50m);
    Comprobar("una reserva web vigente ocupa el cupo", holdCupo.Estado == 201 && contraReserva.Estado == 409, $"{holdCupo.Estado} {contraReserva.Estado}");
    await api.EnviarAsync(HttpMethod.Post, $"/api/intentos-compra/{idCupo}/cancelacion", tPasajero);
    var reservaDos = await Reservar(tPasajero, [reservas.X45]);
    var idDos = Campo(reservaDos.Cuerpo, "intentoId") ?? "sin";
    Comprobar("cancelar libera el cupo", reservaDos.Estado == 201, $"{reservaDos.Estado}");
    var pagoCupo = await PrepararPagoAsync(idDos);
    await Sql($"UPDATE servicio SET capacidad = 0 WHERE servicio_id = '{reservas.X45}'");
    var cupoPagado = await ConfirmarWebAsync(pasajero.Publico, pagoCupo);
    Comprobar("bajada la capacidad, la reserva vigente se paga", cupoPagado.Compra is not null && !cupoPagado.RequiereDevolucion, $"{cupoPagado.RequiereDevolucion}");

    var confirmar = await CrearViajeAsync(Manana(), 4, "VE-22", capacidad: 1);
    var x1 = Campo((await Reservar(tPasajero, [confirmar.X45])).Cuerpo, "intentoId") ?? "sin";
    await Vencer(x1);
    var x2 = Campo((await Reservar(tOtro, [confirmar.X45])).Cuerpo, "intentoId") ?? "sin";
    await Revivir(x1);
    var q1 = await PrepararPagoAsync(x1);
    var q2 = await PrepararPagoAsync(x2);
    var cupos = await Task.WhenAll(ConfirmarWebAsync(pasajero.Publico, q1), ConfirmarWebAsync(otro.Publico, q2));
    Comprobar("dos confirmaciones simultáneas del último cupo sin salida: una compra y una devolución",
        cupos.Count(c => c.Compra is not null) == 1 && cupos.Count(c => c.RequiereDevolucion) == 1, string.Join(",", cupos.Select(c => c.RequiereDevolucion)));

    // ---------- Último lugar en simultáneo ----------
    async Task Carrera(string nombre, int capacidad, Func<Viaje, string> servicio, decimal importe, bool parados, params Func<string, Task<(int Estado, string Cuerpo)>>[] quienes)
    {
        for (var vuelta = 0; vuelta < 3; vuelta++)
        {
            var v = await CrearViajeAsync(Manana(), 1, "VE-22", capacidad: capacidad);
            if (parados) await Vender(tVendedor, [v.S13], 300m);
            var id = servicio(v);
            var resultados = await Task.WhenAll(quienes.Select(q => q(id)));
            var ocupantes = await Escalar($"SELECT COUNT(*) FROM tramo_intento_compra ti WHERE ti.servicio_id = '{id}'") - (parados && id == v.S13 ? 1 : 0);
            Comprobar($"{nombre}, vuelta {vuelta + 1}: entra uno solo y ningún 500",
                resultados.Count(r => r.Estado == 201) == 1 && resultados.Count(r => r.Estado == 409) == quienes.Length - 1 && ocupantes == 1,
                $"{Estados(resultados)} ocupantes {ocupantes}");
        }
    }
    await FijarMaximo("VE-22", 1);
    Func<string, Task<(int, string)>> WebDe(string token) => s => Reservar(token, [s], true);
    Func<string, Task<(int, string)>> MostradorDe(string token, decimal importe) => s => Vender(token, [s], importe, true);
    await Carrera("último parado, web contra web", 30, v => v.S13, 300m, true, WebDe(tPasajero), WebDe(tOtro), WebDe(tPasajero), WebDe(tOtro));
    await Carrera("último parado, web contra mostrador", 30, v => v.S13, 300m, true, WebDe(tPasajero), MostradorDe(tVendedor, 300m), WebDe(tOtro), MostradorDe(tColega, 300m));
    await Carrera("último parado, mostrador contra mostrador", 30, v => v.S13, 300m, true, MostradorDe(tVendedor, 300m), MostradorDe(tColega, 300m));
    await Carrera("último cupo sin salida, web contra web", 1, v => v.X45, 50m, false, WebDe(tPasajero), WebDe(tOtro), WebDe(tPasajero), WebDe(tOtro));
    await Carrera("último cupo sin salida, web contra mostrador", 1, v => v.X45, 50m, false, WebDe(tPasajero), MostradorDe(tVendedor, 50m), WebDe(tOtro), MostradorDe(tColega, 50m));
    await Carrera("último cupo sin salida, mostrador contra mostrador", 1, v => v.X45, 50m, false, MostradorDe(tVendedor, 50m), MostradorDe(tColega, 50m));

    for (var vuelta = 0; vuelta < 3; vuelta++)
    {
        var v = await CrearViajeAsync(Manana(), 1, "VE-22");
        var juntos = await Task.WhenAll(Vender(tVendedor, [v.S13], 300m, true), Vender(tColega, [v.S13], 300m, true));
        Comprobar($"último asiento contra parado, vuelta {vuelta + 1}: uno va sentado y el otro parado",
            juntos.Count(r => Sentado(r)) == 1 && juntos.Count(r => Parado(r)) == 1, Estados(juntos));
        var w = await CrearViajeAsync(Manana(), 1, "VE-22");
        var sinAvisar = await Task.WhenAll(Reservar(tPasajero, [w.S13]), Vender(tColega, [w.S13], 300m));
        Comprobar($"último asiento sin aceptación, vuelta {vuelta + 1}: uno lo toma y el otro debe aceptar ir parado",
            sinAvisar.Count(r => r.Estado == 201) == 1 && sinAvisar.Count(r => RequiereParado(r, (1, w.S13))) == 1
            && await Escalar($"SELECT COUNT(*) FROM tramo_intento_compra WHERE salida_id = '{w.SalidaId}'") == 1, Estados(sinAvisar));
    }
    var perdido = await CrearViajeAsync(Manana(), 1, "VE-22");
    Comprobar("preparación: la búsqueda muestra asientos", await Disponibilidad(perdido, perdido.S13, 1, 3) == "conAsientos");
    await Vender(tVendedor, [perdido.S13], 300m);
    antes = await Foto();
    var entreTanto = await Reservar(tPasajero, [perdido.S13]);
    Comprobar("si el asiento se ocupa entre la consulta y la reserva, no se reserva nada", RequiereParado(entreTanto, (1, perdido.S13)) && await Foto() == antes, $"{entreTanto.Estado}");

    // ---------- Idempotencia ----------
    var repetir = await CrearViajeAsync(Manana(), 1, "VE-22");
    await Vender(tVendedor, [repetir.S13], 300m);
    var claveWeb = Guid.NewGuid();
    var rechazada = await Reservar(tPasajero, [repetir.S13], null, claveWeb);
    var paralelas = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Reservar(tPasajero, [repetir.S13], true, claveWeb)));
    Comprobar("tras el rechazo, la misma clave con aceptación crea una sola reserva también en paralelo",
        RequiereParado(rechazada, (1, repetir.S13)) && paralelas.Count(r => r.Estado == 201) == 1 && paralelas.Count(r => r.Estado == 200) == 5
        && paralelas.Select(r => r.Cuerpo).Distinct().Count() == 1, Estados(paralelas));
    antes = await Foto();
    var otraAceptacion = await Reservar(tPasajero, [repetir.S13], null, claveWeb);
    var otraAceptacionFalsa = await Reservar(tPasajero, [repetir.S13], false, claveWeb);
    Comprobar("la misma clave con otra aceptación se rechaza", otraAceptacion.Estado == 409 && otraAceptacionFalsa.Estado == 409
        && otraAceptacion.Cuerpo.Contains("clave") && await Foto() == antes, $"{otraAceptacion.Estado} {otraAceptacion.Cuerpo}");
    await FijarMaximo("VE-22", 0);
    var reintentoWeb = await Reservar(tPasajero, [repetir.S13], true, claveWeb);
    Comprobar("repetir una reserva guardada responde lo mismo aunque cambie el máximo", reintentoWeb.Estado == 200 && reintentoWeb.Cuerpo == paralelas[0].Cuerpo, $"{reintentoWeb.Estado}");
    await FijarMaximo("VE-22", 1);
    var sinCampo = await CrearViajeAsync(Manana(), 1, "VE-22");
    var claveSinCampo = Guid.NewGuid();
    var primeraSinCampo = await Reservar(tPasajero, [sinCampo.S13], null, claveSinCampo);
    var conFalsoIgual = await Reservar(tPasajero, [sinCampo.S13], false, claveSinCampo);
    var conOtraAceptacion = await Reservar(tPasajero, [sinCampo.S13], true, claveSinCampo);
    Comprobar("sin el campo y con falso son el mismo contenido; con verdadero es otro",
        primeraSinCampo.Estado == 201 && conFalsoIgual.Estado == 200 && conOtraAceptacion.Estado == 409, $"{primeraSinCampo.Estado} {conFalsoIgual.Estado} {conOtraAceptacion.Estado}");

    var ventaRepetida = await CrearViajeAsync(Manana(), 1, "VE-22");
    await Vender(tVendedor, [ventaRepetida.S13], 300m);
    var claveVenta = Guid.NewGuid();
    var rafaga = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Vender(tVendedor, [ventaRepetida.S13], 300m, true, claveVenta)));
    Comprobar("repetir una venta parada en paralelo deja una venta, un ticket y un cobro",
        rafaga.Count(r => r.Estado == 201) == 1 && rafaga.Count(r => r.Estado == 200) == 5 && rafaga.Select(r => r.Cuerpo).Distinct().Count() == 1
        && await Parados(ventaRepetida) == 1, Estados(rafaga));
    antes = await Foto();
    var ventaSinAceptar = await Vender(tVendedor, [ventaRepetida.S13], 300m, null, claveVenta);
    Comprobar("la misma clave de venta con otra aceptación se rechaza", ventaSinAceptar.Estado == 409 && Campo(ventaSinAceptar.Cuerpo, "codigo") == "claveReutilizada" && await Foto() == antes, $"{ventaSinAceptar.Cuerpo}");
    // La huella de una venta sin aceptación es la que guardaba la API anterior: un reintento posterior al despliegue la encuentra.
    var vieja = await CrearViajeAsync(Manana(), 2, "VE-22");
    var claveVieja = Guid.NewGuid();
    var ventaVieja = await Vender(tVendedor, [vieja.S13], 300m, null, claveVieja);
    var huellaAnterior = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        "{\"Tramos\":[{\"ServicioId\":\"" + vieja.S13 + "\",\"NumeroAsiento\":null}],\"Importe\":\"300.00\",\"Nombre\":null,\"Contacto\":null}")));
    var huellaGuardada = await Texto($"SELECT huella FROM venta_mostrador WHERE clave_venta = '{claveVieja}'");
    var falsaVieja = await Vender(tVendedor, [vieja.S13], 300m, false, claveVieja);
    Comprobar("una venta sin aceptación guarda la huella de siempre y se repite con o sin el campo",
        ventaVieja.Estado == 201 && huellaGuardada == huellaAnterior + "|\n" && falsaVieja.Estado == 200 && falsaVieja.Cuerpo == ventaVieja.Cuerpo, $"{falsaVieja.Estado} {huellaGuardada}");

    // ---------- El bloqueo propio serializa el cupo y los parados: se toma antes que los contadores ----------
    // Con la fila bloqueada desde afuera, la solicitud espera sin haber tomado todavía el contador.
    async Task<(bool Espero, bool ContadorLibre, T Resultado)> EsperandoBloqueoAsync<T>(string bloqueo, string prefijo, Func<Task<T>> solicitar)
    {
        await using var db = Contexto();
        await db.Database.OpenConnectionAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(bloqueo);
        var enCurso = Task.Run(solicitar);
        await Task.Delay(1500);
        var espero = !enCurso.IsCompleted;
        var libre = await Capturar(() => Sql($"SELECT ultimo FROM contador_entidad WHERE prefijo = '{prefijo}' FOR UPDATE NOWAIT")) is null;
        await tx.CommitAsync();
        return (espero, libre, await enCurso);
    }
    string FilaServicio(string id) => $"SELECT servicio_id FROM servicio WHERE servicio_id = '{id}' FOR UPDATE";
    var serie = await CrearViajeAsync(Manana(), 1, "VE-22", capacidad: 5);
    foreach (var (nombre, solicitar) in new (string, Func<Task<(int Estado, string Cuerpo)>>)[]
    {
        ("la reserva web", () => Reservar(tPasajero, [serie.X45])),
        ("la venta de mostrador", () => Vender(tVendedor, [serie.X45], 50m)),
    })
    {
        var r = await EsperandoBloqueoAsync(FilaServicio(serie.X45), "IC-", solicitar);
        Comprobar($"sin salida, {nombre} se serializa sobre la fila del servicio antes del contador IC-",
            r.Espero && r.ContadorLibre && r.Resultado.Estado == 201, $"{r.Espero} {r.ContadorLibre} {r.Resultado.Estado}");
    }
    var porConfirmar = Campo((await Reservar(tPasajero, [serie.X45])).Cuerpo, "intentoId") ?? "sin";
    var pagoSinSalida = await PrepararPagoAsync(porConfirmar);
    var enServicio = await EsperandoBloqueoAsync(FilaServicio(serie.X45), "CO-", () => ConfirmarWebAsync(pasajero.Publico, pagoSinSalida));
    Comprobar("la confirmación sin salida toma la fila del servicio antes que los contadores",
        enServicio.Espero && enServicio.ContadorLibre && enServicio.Resultado.Compra is not null, $"{enServicio.Espero} {enServicio.ContadorLibre}");
    await Vender(tVendedor, [serie.S13], 300m);
    var paradaPorConfirmar = Campo((await Reservar(tPasajero, [serie.S13], true)).Cuerpo, "intentoId") ?? "sin";
    var pagoParado = await PrepararPagoAsync(paradaPorConfirmar);
    var enSalida = await EsperandoBloqueoAsync($"SELECT fecha FROM salida WHERE salida_id = '{serie.SalidaId}' FOR UPDATE", "CO-",
        () => ConfirmarWebAsync(pasajero.Publico, pagoParado));
    Comprobar("la confirmación de un parado toma la salida antes que los contadores",
        enSalida.Espero && enSalida.ContadorLibre && enSalida.Resultado.Compra is not null, $"{enSalida.Espero} {enSalida.ContadorLibre}");

    // ---------- Inicio del pago por HTTP de una reserva parada, también con el máximo ya bajado ----------
    await FijarMaximo("VE-22", 1);
    var pagar = await CrearViajeAsync(Manana(), 1, "VE-22");
    await Vender(tVendedor, [pagar.S13], 300m);
    var porPagar = Campo((await Reservar(tPasajero, [pagar.S13], true)).Cuerpo, "intentoId") ?? "sin";
    await FijarMaximo("VE-22", 0);
    var huella = Campo((await api.EnviarAsync(HttpMethod.Get, $"/api/intentos-compra/{porPagar}/cotizacion", tPasajero)).Cuerpo, "huellaCotizacion");
    // Sin proveedor en esta suite: el pago se reserva y la llamada saliente falla en la trampa local.
    api.OlvidarLlamadas();
    var inicio = await api.EnviarAsync(HttpMethod.Post, $"/api/intentos-compra/{porPagar}/pagos", tPasajero, new { huellaCotizacionAceptada = huella });
    Comprobar("bajado el máximo, la reserva parada vigente inicia su pago por la tarifa del tramo",
        api.LlamadasExternas > 0 && await Escalar($"SELECT COUNT(*) FROM pago WHERE intento_id = '{porPagar}' AND importe_esperado = 300") == 1,
        $"{inicio.Estado} {inicio.Cuerpo}");

    // ---------- Confirmación y mostrador a la vez sobre el último lugar ----------
    await FijarMaximo("VE-22", 1);
    foreach (var (nombre, parados) in new[] { ("último parado", true), ("último cupo sin salida", false) })
    {
        for (var vuelta = 0; vuelta < 3; vuelta++)
        {
            var v = await CrearViajeAsync(Manana(), 1, "VE-22", capacidad: 1);
            if (parados) await Vender(tVendedor, [v.S13], 300m);
            var servicio = parados ? v.S13 : v.X45;
            var intento = Campo((await Reservar(tPasajero, [servicio], true)).Cuerpo, "intentoId") ?? "sin";
            var pago = await PrepararPagoAsync(intento);
            var confirmacion = ConfirmarWebAsync(pasajero.Publico, pago);
            var venta = Vender(tVendedor, [servicio], parados ? 300m : 50m, true);
            await Task.WhenAll(confirmacion, venta);
            Comprobar($"{nombre}, confirmación contra mostrador, vuelta {vuelta + 1}: se emite solo el de la reserva",
                confirmacion.Result.Compra is not null && venta.Result.Estado == 409
                && await Escalar($"SELECT COUNT(*) FROM tramo_intento_compra WHERE servicio_id = '{servicio}'") == (parados ? 2 : 1),
                $"{confirmacion.Result.RequiereDevolucion} {venta.Result.Estado}");
        }
    }

    // ---------- Costo de la búsqueda ----------
    var muchos = await CrearViajeAsync(Manana(), 4, "VE-22");
    var reloj = System.Diagnostics.Stopwatch.StartNew();
    for (var n = 0; n < 20; n++) await Itinerarios(muchos, muchos.Paradas[0], muchos.Paradas[3]);
    reloj.Stop();
    Console.WriteLine($"INFO: búsqueda con disponibilidad, promedio de 20: {reloj.ElapsedMilliseconds / 20.0:F1} ms; "
        + $"tramos guardados en la base: {await Escalar("SELECT COUNT(*) FROM tramo_intento_compra")}");
    foreach (var (nombre, consulta) in new[]
    {
        ("lugares parados de las salidas", $"SELECT * FROM tramo_intento_compra WHERE salida_id IN ('{muchos.SalidaId}', '{vieja.SalidaId}') AND parado = 1"),
        ("cupo de los servicios sin asiento", $"SELECT * FROM tramo_intento_compra WHERE servicio_id IN ('{muchos.X45}', '{vieja.X45}') AND politica_asiento = 'SinAsiento'"),
    })
    {
        var plan = await Texto("EXPLAIN FORMAT=TRADITIONAL " + consulta);
        Console.WriteLine($"INFO: EXPLAIN {nombre}: {plan.TrimEnd()}");
        Comprobar($"la consulta de {nombre} usa un índice", plan.Split('|') is { Length: > 6 } c && c[6] != "NULL", plan);
    }

    // Una salida con las paradas P1..P4 y sus servicios numerados, y un servicio sin asientos ni salida P4-P5.
    async Task<Viaje> CrearViajeAsync(DateTime fecha, int asientos, string vehiculo, int capacidad = 30)
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        await using var db = Contexto();
        await using var tx = await db.Database.BeginTransactionAsync();
        var paradas = Enumerable.Range(1, 5).Select(n => new Parada { Nombre = $"P{n} {sufijo}" }).ToArray();
        var salida = new Salida { Id = await new ContadoresRepository(db, new Correlativo()).IncrementarAsync("SA-"), Fecha = DateOnly.FromDateTime(fecha), VehiculoId = vehiculo };
        db.AddRange(paradas);
        db.Add(salida);
        db.AddRange(Enumerable.Range(1, 4).Select(n => new ParadaSalida { SalidaId = salida.Id, Orden = n, ParadaId = paradas[n - 1].Id }));
        db.AddRange(Enumerable.Range(1, asientos).Select(n => new AsientoSalida { SalidaId = salida.Id, NumeroAsiento = n }));
        var comienzo = fecha.Date.AddHours(9);
        string Con(int origen, int destino, int desde, int hasta, decimal importe, bool numerado = true)
        {
            var tramo = new Tramo { OrigenId = paradas[origen - 1].Id, DestinoId = paradas[destino - 1].Id };
            var servicio = new Servicio
            {
                TramoId = tramo.Id, Salida = comienzo.AddMinutes(desde), Llegada = comienzo.AddMinutes(hasta), Capacidad = numerado ? 30 : capacidad,
                PoliticaAsiento = numerado ? PoliticaAsiento.AsignacionAutomatica : PoliticaAsiento.SinAsiento,
                SalidaId = numerado ? salida.Id : null, OrdenEmbarque = numerado ? origen : null, OrdenDesembarque = numerado ? destino : null
            };
            db.Add(tramo);
            db.Add(servicio);
            db.Add(new Tarifa { TramoId = tramo.Id, Importe = importe, VigenteDesde = fecha.Date, VigenteHasta = fecha.Date });
            return servicio.Id;
        }
        var viaje = new Viaje(salida.Id, fecha, paradas.Select(p => p.Id).ToArray(),
            Con(1, 2, 0, 20, 100m), Con(2, 3, 30, 50, 200m), Con(3, 4, 60, 80, 150m), Con(1, 3, 0, 50, 300m), Con(2, 4, 30, 80, 350m), Con(1, 4, 0, 80, 450m),
            Con(4, 5, 90, 110, 50m, numerado: false));
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return viaje;
    }

    async Task<(string Id, string Publico, string Correo)> CrearCuentaAsync(RolIngreso rol, string nombre)
    {
        await using var db = Contexto();
        var cuentas = new CuentasRepository(db, new ContadoresRepository(db, new Correlativo()), new PasswordHasher<Usuario>());
        var registro = await cuentas.BuscarRolAsync(rol) ?? await cuentas.CrearRolAsync(rol);
        var usuario = await cuentas.CrearUsuarioAsync("Prueba", $"{nombre}.{marca}@example.test", contrasena, registro.Identificador);
        return (usuario.Identificador, usuario.IdentificadorPublico, usuario.Correo);
    }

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
}

sealed record Viaje(string SalidaId, DateTime Fecha, string[] Paradas, string S12, string S23, string S34, string S13, string S24, string S14, string X45);
