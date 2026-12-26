using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using API_Berruti.Data;
using API_Berruti.Data.Catalogo;
using API_Berruti.DTOs.Authentication;
using API_Berruti.Models.Authentication;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Security.Authentication;
using API_Berruti.Services.Identifiers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

// FIN-045-01: agencias, rol Vendedor y autorización de mostrador, comprobados por HTTP contra el API real (proceso aparte,
// Production detrás de un proxy simulado) y MySQL real. La base solo se lee para comprobar lo guardado; se escribe
// directamente solo para lo que ningún endpoint hace (desactivar una cuenta, quitar un vínculo, forzar una falla).
// Usa SOLO la base de prueba dedicada de compras. Las filas se conservan. Sin los flags no lee variables ni abre conexiones.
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
    return Convert.ToInt64(await comando.ExecuteScalarAsync());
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

if (migrar) await MigracionAsync(); else await RecorridoAsync();
Console.WriteLine($"{pruebas - fallos}/{pruebas} PASS, {fallos} FAIL.");
return fallos == 0 ? 0 : 1;

// La migración corre sola contra la base desplegada: se aplica sobre una base poblada con el esquema anterior.
async Task MigracionAsync()
{
    const string Anterior = "20261223031851_RecuperacionContrasena";
    if (await Escalar("SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE()") != 0)
        throw new InvalidOperationException("--migrate requiere una base de prueba vacía; no se limpia nada.");
    await using (var db = Contexto()) await db.GetService<IMigrator>().MigrateAsync(Anterior);
    // El contador RO- va detrás del mayor id a propósito (hubo altas manuales con huecos): la migración no debe chocar.
    await Sql("INSERT INTO contador_entidad (prefijo, ultimo) VALUES ('US-', 2), ('RO-', 2)");
    await Sql("INSERT INTO rol (rol_id, nombre) VALUES ('RO-1', 'Pasajero'), ('RO-3', 'Administrador')");
    await Sql("INSERT INTO usuario (usuario_id, identificador_publico, nombre, correo, contrasena, activo, version_credencial) VALUES "
        + "('US-1', 'publico-uno', 'Uno', 'uno@example.test', 'hash-uno', 1, 0), ('US-2', 'publico-dos', 'Dos', 'dos@example.test', 'hash-dos', 1, 3)");
    await Sql("INSERT INTO usuario_rol (usuario_id, rol_id) VALUES ('US-1', 'RO-1'), ('US-2', 'RO-3')");
    await Sql("INSERT INTO auditoria_administrativa (actor_usuario_id, fecha_utc, accion, recurso, identificador_publico_objetivo, detalle_seguro) "
        + "VALUES ('US-2', '2026-12-01 00:00:00', 'asignar_rol', 'usuario', 'publico-uno', 'Pasajero')");
    const string Filas = "SELECT usuario_id, identificador_publico, nombre, correo, contrasena, activo, version_credencial FROM usuario ORDER BY usuario_id";
    const string Membresias = "SELECT usuario_id, rol_id FROM usuario_rol ORDER BY usuario_id";
    const string Auditoria = "SELECT * FROM auditoria_administrativa ORDER BY auditoria_id";
    var antes = (await Texto(Filas), await Texto(Membresias), await Texto(Auditoria));

    var error = await Capturar(async () => { await using var db = Contexto(); await db.Database.MigrateAsync(); });
    Comprobar("las migraciones pendientes se aplican sobre una base poblada", error is null, error?.GetType().Name + " " + error?.Message);
    Comprobar("usuarios, membresías y auditoría quedan idénticos",
        antes == (await Texto(Filas), await Texto(Membresias), await Texto(Auditoria)));
    var roles = await Texto("SELECT rol_id, nombre FROM rol ORDER BY rol_id");
    Comprobar("agrega el rol Vendedor con el id siguiente y conserva los demás", roles == "RO-1|Pasajero|\nRO-3|Administrador|\nRO-4|Vendedor|\n", roles);
    var contadores = await Texto("SELECT prefijo, ultimo FROM contador_entidad WHERE prefijo IN ('RO-', 'US-') ORDER BY prefijo");
    Comprobar("el contador RO- queda en el id usado y US- no cambia", contadores == "RO-|4|\nUS-|2|\n", contadores);
    var tablas = await Escalar("SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME IN ('agencia', 'vendedor_agencia')");
    Comprobar("crea las tablas agencia y vendedor_agencia", tablas == 2);
    var rechazado = await Capturar(() => Sql("INSERT INTO rol (rol_id, nombre) VALUES ('RO-9', 'Otro')"));
    Comprobar("ck_rol_nombre sigue rechazando un rol desconocido", rechazado is not null);

    // La demo 2027 guarda el calendario empezando por un UPDATE: si falla un INSERT posterior no debe quedar a medias.
    var catalogo = HorariosPublicados.Construir(HorariosPublicados.LeerRecurso(), []);
    await using (var db = Contexto())
    {
        db.BloquesHorario.AddRange(catalogo.Bloques);
        await db.SaveChangesAsync();
    }
    const string Vigencias = "SELECT clave, vigente_hasta FROM bloque_horario ORDER BY clave";
    var vigencias = await Texto(Vigencias);
    await Sql("CREATE TRIGGER falla_feriado BEFORE INSERT ON feriado FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'falla de prueba'");
    int salida;
    try
    {
        var servicios = new ServiceCollection().AddDbContext<BerrutiDbContext>(o => o.UseMySQL(conexion)).BuildServiceProvider();
        salida = await SeedDemostracion2027.EjecutarAsync(servicios, new Entorno(), [PlanDemostracion2027.Argumento]);
    }
    finally { await Sql("DROP TRIGGER falla_feriado"); }
    Comprobar("si falla la siembra del calendario 2027 no cambia ningún bloque, feriado ni excepción",
        salida == 1 && await Texto(Vigencias) == vigencias && await Escalar("SELECT (SELECT COUNT(*) FROM feriado) + (SELECT COUNT(*) FROM excepcion_calendario)") == 0,
        $"salida={salida}");

    // Down con vendedores: se detiene antes de borrar agencias o vínculos.
    await Sql("INSERT INTO agencia (agencia_id, nombre) VALUES ('agencia-prueba', 'Prueba')");
    await Sql("UPDATE usuario_rol SET rol_id = 'RO-4' WHERE usuario_id = 'US-1'");
    await Sql("INSERT INTO vendedor_agencia (usuario_id, agencia_id) VALUES ('US-1', 'agencia-prueba')");
    var reversa = await Capturar(async () => { await using var db = Contexto(); await db.GetService<IMigrator>().MigrateAsync(Anterior); });
    var quedan = await Escalar("SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME IN ('agencia', 'vendedor_agencia')");
    Comprobar("revertir la migración con un vendedor falla sin borrar agencias ni vínculos",
        reversa is not null && quedan == 2 && await Escalar("SELECT COUNT(*) FROM vendedor_agencia") == 1, $"tablas={quedan}");

    // La reversa rechazada deja revertidas las migraciones posteriores: --run necesita el esquema completo.
    var reaplicacion = await Capturar(async () => { await using var db = Contexto(); await db.Database.MigrateAsync(); });
    await using var final = Contexto();
    var pendientes = (await final.Database.GetPendingMigrationsAsync()).ToList();
    Comprobar("--migrate termina con todas las migraciones aplicadas", reaplicacion is null && pendientes.Count == 0,
        reaplicacion?.Message ?? string.Join(", ", pendientes));
}

async Task RecorridoAsync()
{
    await using (var db = Contexto())
        if ((await db.Database.GetPendingMigrationsAsync()).Any())
            throw new InvalidOperationException("Hay migraciones pendientes: prepará la base antes de --run.");
    var marca = Guid.NewGuid().ToString("N")[..12];
    var admin = await CrearCuentaAsync(RolIngreso.Administrador, "admin");
    var pasajero = await CrearCuentaAsync(RolIngreso.Pasajero, "pasajero");
    var cobrador = await CrearCuentaAsync(RolIngreso.Cobrador, "cobrador");
    var vendedor = await CrearCuentaAsync(RolIngreso.Pasajero, "vendedor");
    // En una base preparada por otra suite puede faltar el rol (la migración corrió sobre una base vacía).
    await using (var db = Contexto())
    {
        var cuentas = new CuentasRepository(db, new ContadoresRepository(db, new Correlativo()), new PasswordHasher<Usuario>());
        if (await cuentas.BuscarRolAsync(RolIngreso.Vendedor) is null) await cuentas.CrearRolAsync(RolIngreso.Vendedor);
    }

    using var api = await Api.IniciarAsync(conexion);
    var tokenAdmin = await api.IngresarAsync(admin.Correo, contrasena);
    var tokenPasajero = await api.IngresarAsync(pasajero.Correo, contrasena);
    var tokenCobrador = await api.IngresarAsync(cobrador.Correo, contrasena);
    var tokenAntesDeSerVendedor = await api.IngresarAsync(vendedor.Correo, contrasena);

    const string Agencias = "/api/administracion/agencias";
    const string Mostrador = "/api/mostrador/agencia";
    const string Ventas = "/api/mostrador/ventas";
    string Vinculo(string publico) => $"/api/administracion/usuarios/{publico}/agencia";
    string Rol(string publico) => $"/api/administracion/usuarios/{publico}/rol";
    Task<string> Foto() => Texto("SELECT CONCAT('a', agencia_id, nombre) FROM agencia UNION ALL "
        + "SELECT CONCAT('v', usuario_id, agencia_id) FROM vendedor_agencia UNION ALL "
        + "SELECT CONCAT('r', usuario_id, rol_id) FROM usuario_rol UNION ALL "
        + "SELECT CONCAT('h', auditoria_id) FROM auditoria_administrativa UNION ALL "
        + "SELECT CONCAT('c', usuario_id, ':', version_credencial) FROM usuario ORDER BY 1");
    async Task<long> Auditorias(string accion, string objetivo) =>
        await Escalar($"SELECT COUNT(*) FROM auditoria_administrativa WHERE accion = '{accion}' AND identificador_publico_objetivo = '{objetivo}'");
    Task<long> Vinculos(string usuarioId) => Escalar($"SELECT COUNT(*) FROM vendedor_agencia WHERE usuario_id = '{usuarioId}'");
    Task<long> Version(string usuarioId) => Escalar($"SELECT version_credencial FROM usuario WHERE usuario_id = '{usuarioId}'");
    static string? Campo(string cuerpo, params string[] ruta)
    {
        try
        {
            var elemento = JsonDocument.Parse(cuerpo).RootElement;
            foreach (var nombre in ruta)
                if (elemento.ValueKind != JsonValueKind.Object || !elemento.TryGetProperty(nombre, out elemento)) return null;
            return elemento.ValueKind == JsonValueKind.String ? elemento.GetString() : elemento.GetRawText();
        }
        catch (JsonException) { return null; }
    }

    // ---------- 401 sin sesión ----------
    var antes = await Capturar(async () => { await Foto(); }) is null ? await Foto() : "";
    foreach (var (metodo, ruta) in new[] { (HttpMethod.Get, Agencias), (HttpMethod.Post, Agencias), (HttpMethod.Put, Agencias + "/x"),
        (HttpMethod.Put, Vinculo(vendedor.Publico)), (HttpMethod.Get, Mostrador), (HttpMethod.Post, Ventas), (HttpMethod.Get, Ventas + "/CO-1") })
    {
        var r = await api.EnviarAsync(metodo, ruta, null, new { nombre = "x", agenciaId = "x" });
        Comprobar($"401 sin sesión: {metodo} {ruta.Replace(vendedor.Publico, "{id}")}", r.Estado == 401 && r.Cuerpo == "", $"{r.Estado}");
    }

    // ---------- Agencias ----------
    var alta = await api.EnviarAsync(HttpMethod.Post, Agencias, tokenAdmin, new { nombre = $"  Centro {marca}  " });
    var centro = Campo(alta.Cuerpo, "id") ?? "sin-id";
    Comprobar("el administrador crea una agencia (201, nombre sin espacios de más)",
        alta.Estado == 201 && Campo(alta.Cuerpo, "nombre") == $"Centro {marca}", $"{alta.Estado} {alta.Cuerpo}");
    var norte = Campo((await api.EnviarAsync(HttpMethod.Post, Agencias, tokenAdmin, new { nombre = $"Norte {marca}" })).Cuerpo, "id") ?? "sin-id";
    var lista = await api.EnviarAsync(HttpMethod.Get, Agencias, tokenAdmin);
    Comprobar("el listado incluye las dos agencias", lista.Estado == 200 && lista.Cuerpo.Contains(centro) && lista.Cuerpo.Contains(norte), $"{lista.Estado}");
    Comprobar("crear agencia queda auditado", await Auditorias("crear", centro) == 1);
    var renombre = await api.EnviarAsync(HttpMethod.Put, $"{Agencias}/{norte}", tokenAdmin, new { nombre = $"Norte 2 {marca}" });
    Comprobar("el administrador renombra una agencia y queda auditado",
        renombre.Estado == 200 && Campo(renombre.Cuerpo, "nombre") == $"Norte 2 {marca}" && await Auditorias("actualizar", norte) == 1, $"{renombre.Estado}");
    var igual = await api.EnviarAsync(HttpMethod.Put, $"{Agencias}/{norte}", tokenAdmin, new { nombre = $"Norte 2 {marca}" });
    Comprobar("renombrar con el mismo nombre no agrega auditoría", igual.Estado == 200 && await Auditorias("actualizar", norte) == 1, $"{igual.Estado}");

    antes = await Foto();
    foreach (var (caso, metodo, ruta, cuerpo, estado, codigo) in new (string, HttpMethod, string, object, int, string?)[]
    {
        ("nombre vacío", HttpMethod.Post, Agencias, new { nombre = "   " }, 400, null),
        ("nombre de 101 caracteres", HttpMethod.Post, Agencias, new { nombre = new string('a', 101) }, 400, null),
        ("sin nombre", HttpMethod.Post, Agencias, new { }, 400, null),
        ("nombre repetido sin distinguir mayúsculas", HttpMethod.Post, Agencias, new { nombre = $"CENTRO {marca}" }, 409, "agenciaNombreRepetido"),
        ("nombre repetido que solo difiere en tildes", HttpMethod.Post, Agencias, new { nombre = $"Céntro {marca}" }, 409, "agenciaNombreRepetido"),
        ("nombre sin caracteres visibles", HttpMethod.Post, Agencias, new { nombre = "\u200B" }, 400, null),
        ("nombre solo con caracteres invisibles y espacios", HttpMethod.Post, Agencias, new { nombre = " \u200B\u2060 \uFEFF\u3164 " }, 400, null),
        ("renombrar a un nombre invisible", HttpMethod.Put, $"{Agencias}/{norte}", new { nombre = "\u200D" }, 400, null),
        ("101 caracteres entre espacios", HttpMethod.Post, Agencias, new { nombre = $"  {new string('b', 101)}  " }, 400, null),
        ("renombrar con un id no ASCII", HttpMethod.Put, $"{Agencias}/ñ", new { nombre = "Otra" }, 404, null),
        ("renombrar a un nombre usado", HttpMethod.Put, $"{Agencias}/{norte}", new { nombre = $"Centro {marca}" }, 409, "agenciaNombreRepetido"),
        ("renombrar una agencia inexistente", HttpMethod.Put, $"{Agencias}/no-existe", new { nombre = "Otra" }, 404, null),
    })
    {
        var r = await api.EnviarAsync(metodo, ruta, tokenAdmin, cuerpo);
        Comprobar($"rechazo sin cambios: {caso}", r.Estado == estado && (codigo is null || Campo(r.Cuerpo, "codigo") == codigo) && await Foto() == antes, $"{r.Estado} {r.Cuerpo}");
    }

    var largo = (marca + new string('c', 100))[..100];
    var alLimite = await api.EnviarAsync(HttpMethod.Post, Agencias, tokenAdmin, new { nombre = $"   {largo}   " });
    Comprobar("el límite de 100 se aplica después de recortar", alLimite.Estado == 201 && Campo(alLimite.Cuerpo, "nombre") == largo, $"{alLimite.Estado}");

    // ---------- Rol Vendedor ----------
    var aVendedor = await api.EnviarAsync(HttpMethod.Put, Rol(vendedor.Publico), tokenAdmin, new { rol = "Vendedor" });
    Comprobar("el administrador asigna el rol Vendedor, sin agencia todavía",
        aVendedor.Estado == 200 && Campo(aVendedor.Cuerpo, "usuario", "rol") == "Vendedor" && Campo(aVendedor.Cuerpo, "usuario", "agenciaId") == "null"
        && Campo(aVendedor.Cuerpo, "cambioRealizado") == "true", $"{aVendedor.Estado} {aVendedor.Cuerpo}");
    Comprobar("la cuenta conserva un único rol", await Escalar($"SELECT COUNT(*) FROM usuario_rol WHERE usuario_id = '{vendedor.Id}'") == 1);
    var ingreso = await api.EnviarAsync(HttpMethod.Post, "/api/autenticacion/ingreso", null, new { correo = vendedor.Correo, contrasena });
    var tokenVendedor = Campo(ingreso.Cuerpo, "token") ?? "sin-token";
    Comprobar("el ingreso informa el rol vendedor", ingreso.Estado == 200 && Campo(ingreso.Cuerpo, "rol") == "vendedor", $"{ingreso.Estado}");
    var identidad = await api.EnviarAsync(HttpMethod.Get, "/api/autenticacion/identidad", tokenVendedor);
    Comprobar("identidad responde para un vendedor", identidad.Estado == 200 && Campo(identidad.Cuerpo, "rol") == "vendedor", $"{identidad.Estado}");
    var sinAgencia = await api.EnviarAsync(HttpMethod.Get, Mostrador, tokenVendedor);
    Comprobar("un vendedor sin agencia no opera en el mostrador",
        sinAgencia.Estado == 403 && Campo(sinAgencia.Cuerpo, "codigo") == "vendedorSinAgencia", $"{sinAgencia.Estado} {sinAgencia.Cuerpo}");
    var jwtViejo = await api.EnviarAsync(HttpMethod.Get, Mostrador, tokenAntesDeSerVendedor);
    // Antes: 403, porque el JWT seguía valiendo con el rol anterior. Ahora el cambio de rol cierra la sesión.
    Comprobar("un JWT emitido antes de ser vendedor deja de valer", jwtViejo.Estado == 401, $"{jwtViejo.Estado}");

    // ---------- Vínculo ----------
    var vinculado = await api.EnviarAsync(HttpMethod.Put, Vinculo(vendedor.Publico), tokenAdmin, new { agenciaId = centro });
    Comprobar("el administrador vincula al vendedor con una agencia y queda auditado",
        vinculado.Estado == 200 && Campo(vinculado.Cuerpo, "usuario", "agenciaId") == centro && Campo(vinculado.Cuerpo, "cambioRealizado") == "true"
        && await Auditorias("vincular_agencia", vendedor.Publico) == 1, $"{vinculado.Estado} {vinculado.Cuerpo}");
    var repetido = await api.EnviarAsync(HttpMethod.Put, Vinculo(vendedor.Publico), tokenAdmin, new { agenciaId = centro });
    Comprobar("repetir el vínculo no cambia ni audita",
        repetido.Estado == 200 && Campo(repetido.Cuerpo, "cambioRealizado") == "false" && await Auditorias("vincular_agencia", vendedor.Publico) == 1, $"{repetido.Estado}");
    var mostrador = await api.EnviarAsync(HttpMethod.Get, Mostrador, tokenVendedor);
    Comprobar("el mostrador devuelve la agencia propia",
        mostrador.Estado == 200 && Campo(mostrador.Cuerpo, "id") == centro && Campo(mostrador.Cuerpo, "nombre") == $"Centro {marca}", $"{mostrador.Estado} {mostrador.Cuerpo}");
    var reemplazo = await api.EnviarAsync(HttpMethod.Put, Vinculo(vendedor.Publico), tokenAdmin, new { agenciaId = norte });
    Comprobar("un segundo vínculo reemplaza al anterior y nunca quedan dos",
        reemplazo.Estado == 200 && await Vinculos(vendedor.Id) == 1 && await Auditorias("vincular_agencia", vendedor.Publico) == 2
        && Campo((await api.EnviarAsync(HttpMethod.Get, Mostrador, tokenVendedor)).Cuerpo, "id") == norte, $"{reemplazo.Estado}");
    var duplicado = await Capturar(() => Sql($"INSERT INTO vendedor_agencia (usuario_id, agencia_id) VALUES ('{vendedor.Id}', '{centro}')"));
    Comprobar("la base rechaza una segunda agencia para el mismo vendedor", duplicado is not null && await Vinculos(vendedor.Id) == 1);

    var mismoRol = await api.EnviarAsync(HttpMethod.Put, Rol(vendedor.Publico), tokenAdmin, new { rol = "Vendedor" });
    Comprobar("repetir el rol Vendedor conserva la agencia",
        mismoRol.Estado == 200 && Campo(mismoRol.Cuerpo, "cambioRealizado") == "false" && Campo(mismoRol.Cuerpo, "usuario", "agenciaId") == norte && await Vinculos(vendedor.Id) == 1, $"{mismoRol.Estado} {mismoRol.Cuerpo}");
    var directorio = await api.EnviarAsync(HttpMethod.Get, "/api/administracion/usuarios", tokenAdmin);
    var filas = directorio.Estado == 200 ? JsonDocument.Parse(directorio.Cuerpo).RootElement.EnumerateArray().ToList() : [];
    string? AgenciaDe(string publico) => filas.Where(f => f.GetProperty("identificadorPublico").GetString() == publico)
        .Select(f => f.TryGetProperty("agenciaId", out var a) ? a.GetRawText() : null).SingleOrDefault();
    Comprobar("el directorio informa la agencia de cada vendedor y null para los demás",
        AgenciaDe(vendedor.Publico) == $"\"{norte}\"" && AgenciaDe(pasajero.Publico) == "null", AgenciaDe(vendedor.Publico));

    var segundo = await CrearCuentaAsync(RolIngreso.Pasajero, "segundo");
    await api.EnviarAsync(HttpMethod.Put, Rol(segundo.Publico), tokenAdmin, new { rol = "Vendedor" });
    var comparte = await api.EnviarAsync(HttpMethod.Put, Vinculo(segundo.Publico), tokenAdmin, new { agenciaId = norte });
    Comprobar("una agencia puede tener varios vendedores",
        comparte.Estado == 200 && await Escalar($"SELECT COUNT(*) FROM vendedor_agencia WHERE agencia_id = '{norte}'") == 2, $"{comparte.Estado}");

    antes = await Foto();
    foreach (var (caso, publico, cuerpo, estado, codigo) in new (string, string, object, int, string?)[]
    {
        ("vincular a un pasajero", pasajero.Publico, new { agenciaId = centro }, 409, "cuentaNoVendedora"),
        ("vincular a un cobrador", cobrador.Publico, new { agenciaId = centro }, 409, "cuentaNoVendedora"),
        ("vincular a un administrador", admin.Publico, new { agenciaId = centro }, 409, "cuentaNoVendedora"),
        ("usuario inexistente", "no-existe", new { agenciaId = centro }, 404, null),
        ("agencia inexistente", vendedor.Publico, new { agenciaId = "no-existe" }, 404, null),
        ("agencia con id no ASCII", vendedor.Publico, new { agenciaId = "ñandú" }, 404, null),
        ("usuario con id no ASCII", "ñ", new { agenciaId = centro }, 404, null),
        ("sin agencia en la solicitud", vendedor.Publico, new { }, 400, null),
    })
    {
        var r = await api.EnviarAsync(HttpMethod.Put, Vinculo(publico), tokenAdmin, cuerpo);
        Comprobar($"rechazo sin cambios: {caso}", r.Estado == estado && (codigo is null || Campo(r.Cuerpo, "codigo") == codigo) && await Foto() == antes, $"{r.Estado} {r.Cuerpo}");
    }

    antes = await Foto();
    var rolNoAscii = await api.EnviarAsync(HttpMethod.Put, Rol("ñ"), tokenAdmin, new { rol = "Pasajero" });
    var rolAusente = await api.EnviarAsync(HttpMethod.Put, Rol("no-existe"), tokenAdmin, new { rol = "Pasajero" });
    Comprobar("asignar rol a un id no ASCII responde el mismo 404 que un id desconocido",
        rolNoAscii.Estado == 404 && rolAusente.Estado == 404 && await Foto() == antes, $"{rolNoAscii.Estado}");

    // ---------- 403 por rol ----------
    foreach (var (nombre, token) in new[] { ("pasajero", tokenPasajero), ("cobrador", tokenCobrador), ("vendedor", tokenVendedor) })
    foreach (var (metodo, ruta) in new[] { (HttpMethod.Get, Agencias), (HttpMethod.Post, Agencias), (HttpMethod.Put, $"{Agencias}/{centro}"), (HttpMethod.Put, Vinculo(vendedor.Publico)) })
    {
        var r = await api.EnviarAsync(metodo, ruta, token, new { nombre = $"Intrusa {marca}", agenciaId = centro });
        Comprobar($"403 {nombre}: {metodo} {ruta.Replace(vendedor.Publico, "{id}").Replace(centro, "{agencia}")}", r.Estado == 403 && await Foto() == antes, $"{r.Estado}");
    }
    foreach (var (nombre, token) in new[] { ("pasajero", tokenPasajero), ("cobrador", tokenCobrador), ("administrador", tokenAdmin) })
    {
        var r = await api.EnviarAsync(HttpMethod.Get, Mostrador, token);
        Comprobar($"403 {nombre} en el mostrador", r.Estado == 403, $"{r.Estado}");
        var venta = await api.EnviarAsync(HttpMethod.Post, Ventas, token, new { });
        Comprobar($"403 {nombre} al vender en el mostrador", venta.Estado == 403 && await Foto() == antes, $"{venta.Estado}");
    }

    // Todas las acciones del API: el vendedor solo pasa en las del mostrador, las públicas y las de la propia sesión.
    var acciones = Acciones().ToList();
    var sinRol = acciones.Where(a => a.SoloSesion).Select(a => a.Ruta).Order().ToArray();
    Comprobar("solo salida e identidad aceptan cualquier sesión",
        sinRol.SequenceEqual(["/api/autenticacion/identidad", "/api/autenticacion/salida"]), string.Join(", ", sinRol));
    var publicas = acciones.Where(a => a.Roles.Length == 0 && !a.SoloSesion).Select(a => $"{a.Metodo} {a.Ruta}").Order(StringComparer.Ordinal).ToArray();
    string[] publicasEsperadas = ["GET /WeatherForecast", "GET /api/catalogo", "GET /api/catalogo/salidas", "GET /api/itinerarios",
        "GET /api/mapa/viajes", "GET /api/paradas", "GET /api/servicios/x/asientos", "POST /api/autenticacion/ingreso",
        "POST /api/autenticacion/recuperacion", "POST /api/autenticacion/registro", "POST /api/autenticacion/restablecimiento"];
    Comprobar("las acciones sin autorización son exactamente las públicas conocidas",
        publicas.SequenceEqual(publicasEsperadas), string.Join(", ", publicas));
    var deMostrador = acciones.Where(a => a.Roles.Contains("Vendedor")).Select(a => $"{a.Metodo} {a.Ruta} {string.Join(",", a.Roles)}").Order(StringComparer.Ordinal).ToArray();
    Comprobar("las acciones de mostrador y sus roles son exactamente las conocidas", deMostrador.SequenceEqual(
        ["GET /api/mostrador/agencia Vendedor", "GET /api/mostrador/ventas/x Vendedor,Administrador", "POST /api/mostrador/ventas Vendedor"]), string.Join("; ", deMostrador));
    var ajenas = acciones.Where(a => a.Roles.Length > 0 && !a.Roles.Contains("Vendedor")).ToList();
    var admitidas = new List<string>();
    foreach (var accion in ajenas)
    {
        var r = await api.EnviarAsync(accion.Metodo, accion.Ruta, tokenVendedor, new { });
        if (r.Estado != 403) admitidas.Add($"{accion.Metodo} {accion.Ruta} -> {r.Estado}");
    }
    Comprobar($"403 para el vendedor en las {ajenas.Count} acciones de pasajero, cobrador y administrador",
        ajenas.Count > 40 && admitidas.Count == 0 && await Foto() == antes, string.Join("; ", admitidas));

    // ---------- JWT vigente, datos actuales ----------
    async Task<(int Estado, string? Codigo)> Operar() { var r = await api.EnviarAsync(HttpMethod.Get, Mostrador, tokenVendedor); return (r.Estado, Campo(r.Cuerpo, "codigo")); }
    await Sql($"UPDATE usuario SET activo = 0 WHERE usuario_id = '{vendedor.Id}'");
    var inactiva = await Operar();
    Comprobar("una cuenta desactivada no opera aunque su JWT siga vigente", inactiva == (403, "vendedorNoAutorizado"), $"{inactiva}");
    await Sql($"UPDATE usuario SET activo = 1 WHERE usuario_id = '{vendedor.Id}'");
    await Sql($"DELETE FROM vendedor_agencia WHERE usuario_id = '{vendedor.Id}'");
    var quitada = await Operar();
    Comprobar("al quitar la agencia, el mismo JWT deja de operar", quitada == (403, "vendedorSinAgencia"), $"{quitada}");
    await api.EnviarAsync(HttpMethod.Put, Vinculo(vendedor.Publico), tokenAdmin, new { agenciaId = centro });
    var repuesta = await Operar();
    Comprobar("al vincular de nuevo, el mismo JWT vuelve a operar", repuesta.Estado == 200, $"{repuesta}");
    // Un cambio directo en la base, sin cerrar la sesión: el mostrador igual decide con el rol guardado.
    await Sql($"UPDATE usuario_rol SET rol_id = (SELECT rol_id FROM rol WHERE nombre = 'Cobrador') WHERE usuario_id = '{vendedor.Id}'");
    var sinRolEnBase = await Operar();
    Comprobar("si la base ya no lo tiene como vendedor, el mostrador lo rechaza aunque el JWT valga", sinRolEnBase == (403, "vendedorNoAutorizado"), $"{sinRolEnBase}");
    await Sql($"UPDATE usuario_rol SET rol_id = (SELECT rol_id FROM rol WHERE nombre = 'Vendedor') WHERE usuario_id = '{vendedor.Id}'");

    var version = await Version(vendedor.Id);
    var aCobrador = await api.EnviarAsync(HttpMethod.Put, Rol(vendedor.Publico), tokenAdmin, new { rol = "Cobrador" });
    Comprobar("dejar de ser vendedor borra el vínculo y audita rol y desvínculo",
        aCobrador.Estado == 200 && Campo(aCobrador.Cuerpo, "usuario", "agenciaId") == "null" && await Vinculos(vendedor.Id) == 0
        && await Auditorias("desvincular_agencia", vendedor.Publico) == 1, $"{aCobrador.Estado} {aCobrador.Cuerpo}");
    // Antes: 403 vendedorNoAutorizado con el mismo JWT. Ahora ese JWT ya no autentica.
    var cambiado = await Operar();
    Comprobar("el cambio de rol cierra la sesión del vendedor", cambiado.Estado == 401 && await Version(vendedor.Id) == version + 1, $"{cambiado}");
    await api.EnviarAsync(HttpMethod.Put, Rol(vendedor.Publico), tokenAdmin, new { rol = "Vendedor" });
    Comprobar("volver a ser vendedor no revive el JWT anterior", (await Operar()).Estado == 401 && await Vinculos(vendedor.Id) == 0);
    tokenVendedor = await api.IngresarAsync(vendedor.Correo, contrasena);
    var vuelta = await Operar();
    Comprobar("con un ingreso nuevo tampoco recupera la agencia anterior", vuelta == (403, "vendedorSinAgencia"), $"{vuelta}");

    // ---------- Auditoría en la misma transacción ----------
    await api.EnviarAsync(HttpMethod.Put, Vinculo(vendedor.Publico), tokenAdmin, new { agenciaId = centro });
    antes = await Foto();
    await Sql("CREATE TRIGGER falla_auditoria BEFORE INSERT ON auditoria_administrativa FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'falla de prueba'");
    try
    {
        foreach (var (caso, metodo, ruta, cuerpo) in new (string, HttpMethod, string, object)[]
        {
            ("crear agencia", HttpMethod.Post, Agencias, new { nombre = $"Sin auditoria {marca}" }),
            ("renombrar agencia", HttpMethod.Put, $"{Agencias}/{centro}", new { nombre = $"Sin auditoria 2 {marca}" }),
            ("reemplazar el vínculo", HttpMethod.Put, Vinculo(vendedor.Publico), new { agenciaId = norte }),
            ("cambiar el rol de un vendedor", HttpMethod.Put, Rol(vendedor.Publico), new { rol = "Pasajero" }),
        })
        {
            antes = await Foto();
            var r = await api.EnviarAsync(metodo, ruta, tokenAdmin, cuerpo);
            var despues = await Foto();
            Comprobar($"si falla la auditoría no cambia nada: {caso}", r.Estado >= 500 && despues == antes,
                $"{r.Estado} antes-solo: {string.Join(',', antes.Split('\n').Except(despues.Split('\n')))} después-solo: {string.Join(',', despues.Split('\n').Except(antes.Split('\n')))}");
        }
    }
    finally { await Sql("DROP TRIGGER falla_auditoria"); }

    // ---------- El cambio de rol cierra las sesiones de la cuenta, y solo las suyas ----------
    var otroAdmin = await CrearCuentaAsync(RolIngreso.Administrador, "otroadmin");
    var tokenOtro = await api.IngresarAsync(otroAdmin.Correo, contrasena);
    tokenVendedor = await api.IngresarAsync(vendedor.Correo, contrasena);
    var deAdmin = acciones.Where(a => a.Roles.Contains("Administrador")).ToList();
    var lecturas = deAdmin.Where(a => a.Metodo == HttpMethod.Get).ToList();
    async Task<string> Rechazadas(IEnumerable<Accion> lista, string token, Func<int, bool> mal)
    {
        var halladas = new List<string>();
        foreach (var accion in lista)
        {
            var r = await api.EnviarAsync(accion.Metodo, accion.Ruta, token, new { });
            if (mal(r.Estado)) halladas.Add($"{accion.Metodo} {accion.Ruta} -> {r.Estado}");
        }
        return string.Join("; ", halladas);
    }
    var previas = await Rechazadas(lecturas, tokenOtro, estado => estado is 401 or 403);
    Comprobar("antes del cambio el segundo administrador lee las rutas de administración", lecturas.Count > 5 && previas == "", previas);

    var versionOtro = await Version(otroAdmin.Id);
    var mismo = await api.EnviarAsync(HttpMethod.Put, Rol(otroAdmin.Publico), tokenAdmin, new { rol = "Administrador" });
    Comprobar("asignar el mismo rol no cierra la sesión", mismo.Estado == 200 && await Version(otroAdmin.Id) == versionOtro
        && (await api.EnviarAsync(HttpMethod.Get, Agencias, tokenOtro)).Estado == 200, $"{mismo.Estado}");
    var versionVendedor = await Version(vendedor.Id);
    await api.EnviarAsync(HttpMethod.Put, Vinculo(vendedor.Publico), tokenAdmin, new { agenciaId = norte });
    await api.EnviarAsync(HttpMethod.Put, Vinculo(vendedor.Publico), tokenAdmin, new { agenciaId = centro });
    Comprobar("vincular o reemplazar la agencia no cierra la sesión", await Version(vendedor.Id) == versionVendedor && (await Operar()).Estado == 200);

    var degradado = await api.EnviarAsync(HttpMethod.Put, Rol(otroAdmin.Publico), tokenAdmin, new { rol = "Cobrador" });
    Comprobar("degradar a un administrador incrementa su versión de credencial", degradado.Estado == 200 && await Version(otroAdmin.Id) == versionOtro + 1, $"{degradado.Estado}");
    antes = await Foto();
    var vivas = await Rechazadas(deAdmin, tokenOtro, estado => estado != 401);
    Comprobar($"401 con el JWT anterior en las {deAdmin.Count} acciones de administración, incluidas roles y agencias",
        deAdmin.Count > 30 && deAdmin.Any(a => a.Ruta.Contains("/rol")) && deAdmin.Any(a => a.Ruta.Contains("agencias")) && vivas == "" && await Foto() == antes, vivas);
    Comprobar("el JWT anterior tampoco sirve para identidad", (await api.EnviarAsync(HttpMethod.Get, "/api/autenticacion/identidad", tokenOtro)).Estado == 401);
    var reingreso = await api.EnviarAsync(HttpMethod.Post, "/api/autenticacion/ingreso", null, new { correo = otroAdmin.Correo, contrasena });
    var tokenNuevo = Campo(reingreso.Cuerpo, "token") ?? "sin-token";
    Comprobar("un ingreso nuevo trae el rol nuevo y funciona", Campo(reingreso.Cuerpo, "rol") == "cobrador"
        && (await api.EnviarAsync(HttpMethod.Get, "/api/autenticacion/prueba-cobrador", tokenNuevo)).Estado == 200, $"{reingreso.Estado}");
    var ajenasVivas = new[]
    {
        (await api.EnviarAsync(HttpMethod.Get, Agencias, tokenAdmin)).Estado,
        (await api.EnviarAsync(HttpMethod.Get, "/api/autenticacion/prueba-pasajero", tokenPasajero)).Estado,
        (await api.EnviarAsync(HttpMethod.Get, "/api/autenticacion/prueba-cobrador", tokenCobrador)).Estado,
        (await Operar()).Estado
    };
    Comprobar("las sesiones de las demás cuentas siguen valiendo", ajenasVivas.All(e => e == 200), string.Join(",", ajenasVivas));
    await api.EnviarAsync(HttpMethod.Put, Rol(otroAdmin.Publico), tokenAdmin, new { rol = "Administrador" });
    tokenOtro = await api.IngresarAsync(otroAdmin.Correo, contrasena);
    var propio = await api.EnviarAsync(HttpMethod.Put, Rol(otroAdmin.Publico), tokenOtro, new { rol = "Pasajero" });
    Comprobar("quien cambia su propio rol recibe la respuesta y pierde la sesión",
        propio.Estado == 200 && (await api.EnviarAsync(HttpMethod.Get, Agencias, tokenOtro)).Estado == 401, $"{propio.Estado}");

    // Un cambio de rol que esperaba la fila del usuario mientras se vinculaba borra también ese vínculo.
    var enEspera = await CrearCuentaAsync(RolIngreso.Pasajero, "espera");
    await api.EnviarAsync(HttpMethod.Put, Rol(enEspera.Publico), tokenAdmin, new { rol = "Vendedor" });
    await using (var db = Contexto())
    {
        await using var bloqueo = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync($"SELECT usuario_id FROM usuario WHERE usuario_id = '{enEspera.Id}' FOR UPDATE");
        var cambio = api.EnviarAsync(HttpMethod.Put, Rol(enEspera.Publico), tokenAdmin, new { rol = "Pasajero" });
        await Task.Delay(1000);
        var esperaba = !cambio.IsCompleted;
        await db.Database.ExecuteSqlRawAsync($"INSERT INTO vendedor_agencia (usuario_id, agencia_id) VALUES ('{enEspera.Id}', '{centro}')");
        await bloqueo.CommitAsync();
        var r = await cambio;
        Comprobar("el cambio de rol que esperaba la fila borra el vínculo creado mientras tanto",
            esperaba && r.Estado == 200 && await Vinculos(enEspera.Id) == 0 && await Auditorias("desvincular_agencia", enEspera.Publico) == 1, $"{r.Estado} esperaba={esperaba}");
    }

    // ---------- Concurrencia ----------
    var malas = new List<string>();
    for (var ronda = 0; ronda < 25; ronda++)
    {
        var cuenta = await CrearCuentaAsync(RolIngreso.Pasajero, $"carrera{ronda}");
        await api.EnviarAsync(HttpMethod.Put, Rol(cuenta.Publico), tokenAdmin, new { rol = "Vendedor" });
        var respuestas = await Task.WhenAll(new[] { centro, norte, centro, norte }
            .Select(agencia => api.EnviarAsync(HttpMethod.Put, Vinculo(cuenta.Publico), tokenAdmin, new { agenciaId = agencia })));
        var cambios = respuestas.Count(r => r.Estado == 200 && Campo(r.Cuerpo, "cambioRealizado") == "true");
        var quedan = await Vinculos(cuenta.Id);
        var auditadas = await Auditorias("vincular_agencia", cuenta.Publico);
        if (respuestas.Any(r => r.Estado is not (200 or 409)) || cambios < 1 || quedan != 1 || auditadas != cambios)
            malas.Add($"#{ronda}: {string.Join(",", respuestas.Select(r => r.Estado))} vínculos={quedan} auditoría={auditadas}/{cambios}");
    }
    Comprobar("25 rondas de vínculos simultáneos: siempre una sola agencia y una auditoría por cambio", malas.Count == 0, string.Join("; ", malas));

    malas.Clear();
    for (var ronda = 0; ronda < 25; ronda++)
    {
        var cuenta = await CrearCuentaAsync(RolIngreso.Pasajero, $"cruce{ronda}");
        await api.EnviarAsync(HttpMethod.Put, Rol(cuenta.Publico), tokenAdmin, new { rol = "Vendedor" });
        if (ronda % 2 == 0) await api.EnviarAsync(HttpMethod.Put, Vinculo(cuenta.Publico), tokenAdmin, new { agenciaId = centro });
        var respuestas = await Task.WhenAll(
            api.EnviarAsync(HttpMethod.Put, Vinculo(cuenta.Publico), tokenAdmin, new { agenciaId = norte }),
            api.EnviarAsync(HttpMethod.Put, Rol(cuenta.Publico), tokenAdmin, new { rol = "Pasajero" }));
        var esVendedor = await Escalar($"SELECT COUNT(*) FROM usuario_rol m JOIN rol r ON r.rol_id = m.rol_id WHERE m.usuario_id = '{cuenta.Id}' AND r.nombre = 'Vendedor'");
        var quedan = await Vinculos(cuenta.Id);
        if (respuestas.Any(r => r.Estado is not (200 or 409)) || (esVendedor == 0 && quedan != 0))
            malas.Add($"#{ronda}: {string.Join(",", respuestas.Select(r => r.Estado))} vendedor={esVendedor} vínculos={quedan}");
    }
    Comprobar("25 rondas de vínculo contra cambio de rol: nunca queda un vínculo en una cuenta no vendedora", malas.Count == 0, string.Join("; ", malas));

    async Task<(string Id, string Publico, string Correo)> CrearCuentaAsync(RolIngreso rol, string nombre)
    {
        await using var db = Contexto();
        var cuentas = new CuentasRepository(db, new ContadoresRepository(db, new Correlativo()), new PasswordHasher<Usuario>());
        var fila = await cuentas.BuscarRolAsync(rol) ?? await cuentas.CrearRolAsync(rol);
        var usuario = await cuentas.CrearUsuarioAsync("Prueba", $"{nombre}.{marca}@example.test", contrasena, fila.Identificador);
        return (usuario.Identificador, usuario.IdentificadorPublico, usuario.Correo);
    }
}

static IEnumerable<Accion> Acciones()
{
    foreach (var controlador in typeof(PoliticaSesion).Assembly.GetTypes().Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract))
    foreach (var metodo in controlador.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
    foreach (var http in metodo.GetCustomAttributes<HttpMethodAttribute>())
    {
        var base_ = controlador.GetCustomAttribute<RouteAttribute>()?.Template ?? "";
        base_ = base_.Replace("[controller]", controlador.Name.Replace("Controller", ""));
        var ruta = "/" + string.Join("/", new[] { base_, http.Template ?? "" }.Where(p => p.Length > 0));
        ruta = System.Text.RegularExpressions.Regex.Replace(ruta, @"\{fecha[^}]*\}", "2099-01-01");
        ruta = System.Text.RegularExpressions.Regex.Replace(ruta, @"\{[^}]*:guid\}", Guid.Empty.ToString());
        ruta = System.Text.RegularExpressions.Regex.Replace(ruta, @"\{[^}]*\}", "x");
        var atributos = controlador.GetCustomAttributes<AuthorizeAttribute>().Concat(metodo.GetCustomAttributes<AuthorizeAttribute>()).ToList();
        var anonima = metodo.IsDefined(typeof(AllowAnonymousAttribute)) || controlador.IsDefined(typeof(AllowAnonymousAttribute));
        var roles = anonima ? [] : atributos.Where(a => a.Roles is not null).SelectMany(a => a.Roles!.Split(',')).ToArray();
        yield return new Accion(new HttpMethod(http.HttpMethods.First()), ruta, roles, !anonima && atributos.Count > 0 && roles.Length == 0);
    }
}

sealed class Entorno : IHostEnvironment
{
    public string EnvironmentName { get; set; } = "PurchaseTests";
    public string ApplicationName { get; set; } = "API-Berruti";
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}

sealed record Accion(HttpMethod Metodo, string Ruta, string[] Roles, bool SoloSesion);

sealed class Api : IDisposable
{
    private readonly Process _proceso;
    private readonly HttpClient _http;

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
        var proceso = Process.Start(inicio)!;
        proceso.OutputDataReceived += (_, _) => { };
        proceso.ErrorDataReceived += (_, _) => { };
        proceso.BeginOutputReadLine();
        proceso.BeginErrorReadLine();
        var api = new Api(proceso, puerto);
        for (var intento = 0; intento < 100; intento++)
        {
            if (proceso.HasExited) throw new InvalidOperationException($"El API terminó al arrancar ({proceso.ExitCode}).");
            try { using var _ = await api._http.GetAsync("/api/autenticacion/identidad"); return api; }
            catch (HttpRequestException) { await Task.Delay(200); }
        }
        api.Dispose();
        throw new InvalidOperationException("El API no respondió.");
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
    }
}
