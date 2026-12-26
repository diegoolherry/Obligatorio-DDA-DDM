using System.Collections.Concurrent;
using System.Data.Common;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using API_Berruti.Controllers;
using API_Berruti.Data;
using API_Berruti.DTOs.Authentication;
using API_Berruti.Models.Authentication;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Security.Authentication;
using API_Berruti.Services.Correos;
using API_Berruti.Services.Identifiers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

// FIN-044 (S5-S8): recuperación de contraseña por HTTP real (Kestrel de loopback) contra el MySQL de pruebas dedicado.
// Todo se observa por los endpoints; la base solo se lee para comprobar lo guardado. Los tokens nunca se imprimen.
// Las filas se conservan: no hay limpieza.
static class RecuperacionContrasenaChecks
{
    private const string Recuperacion = "/api/autenticacion/recuperacion";
    private const string Restablecimiento = "/api/autenticacion/restablecimiento";
    private const string ClaveJwt = "clave-sintetica-solo-pruebas-recuperacion-0123456789";
    private const string Emisor = "berruti-api-prueba";
    private const string Audiencia = "berruti-clientes-prueba";
    private const string CuerpoAceptado =
        "{\"mensaje\":\"Si el correo corresponde a una cuenta, vas a recibir un enlace para restablecer la contraseña.\"}";
    private const string CuerpoEnlaceInvalido =
        "{\"codigo\":\"enlaceInvalido\",\"mensaje\":\"El enlace no es válido o ya venció. Pedí uno nuevo.\"}";
    private const string CuerpoNoDisponible =
        "{\"codigo\":\"recuperacionNoDisponible\",\"mensaje\":\"La recuperación de contraseña no está disponible en este entorno.\"}";

    private sealed record Cuenta(string Id, string Publico, string Correo, string Contrasena);

    public static async Task EjecutarAsync(string conexion, string contrasena)
    {
        var salidaOriginal = Console.Out;
        var errorOriginal = Console.Error;
        var captura = new CapturaConsola(salidaOriginal);
        Console.SetOut(captura);
        Console.SetError(new CapturaConsola(errorOriginal, captura));
        try { await CasosAsync(conexion, contrasena, captura); }
        finally
        {
            Console.SetOut(salidaOriginal);
            Console.SetError(errorOriginal);
        }
    }

    private static async Task CasosAsync(string conexion, string contrasena, CapturaConsola consola)
    {
        var reloj = new RelojPrueba(new DateTimeOffset(DateTime.UtcNow.Ticks / 10 * 10, TimeSpan.Zero));
        var fallo = new FalloDespuesDeGuardar();
        var commits = new ContadorCommits();
        await using var api = await Api.CrearAsync(conexion, "Development", reloj, null, fallo, commits);

        // ---------- Registro, ingreso y roles existentes; tokens sin versión (anteriores al cambio) siguen valiendo ----------
        var marca = Guid.NewGuid().ToString("N");
        var correoAlta = $"rec-{marca}@example.invalid";
        var alta = await api.PostAsync("/api/autenticacion/registro", new { nombre = "Recupera", correo = correoAlta, contrasena });
        Verificar(alta.Estado == 201 && alta.Cuerpo == $"{{\"correo\":\"{correoAlta}\",\"rol\":\"pasajero\"}}",
            "recovery: registration keeps its 201 contract");
        var cuenta = await LeerCuentaAsync(conexion, correoAlta, contrasena);
        var sesion = await IngresarAsync(api, cuenta.Correo, cuenta.Contrasena);
        var anterior = SinVersion(cuenta.Publico);
        Verificar(await api.IdentidadAsync(sesion) == (200, "") && await api.IdentidadAsync(anterior) == (200, ""),
            "recovery: an existing account logs in, and a JWT without the version claim is still accepted before any reset");

        // ---------- S6: misma respuesta para cuenta desconocida, inactiva, limitada o atendida ----------
        var inactiva = await CrearCuentaAsync(conexion, contrasena, RolIngreso.Pasajero);
        await ActivarAsync(conexion, inactiva, false);
        consola.Enlaces.Clear();
        var desconocida = await api.PostAsync(Recuperacion, new { correo = $"no-existe-{marca}@example.invalid" });
        var deInactiva = await api.PostAsync(Recuperacion, new { correo = inactiva.Correo });
        var otroCasing = await api.PostAsync(Recuperacion, new { correo = cuenta.Correo.ToUpperInvariant() });
        Verificar(consola.Enlaces.IsEmpty && await LeerFilaAsync(conexion, inactiva) is null && await LeerFilaAsync(conexion, cuenta) is null,
            "recovery: unknown, inactive and differently cased emails store no token and deliver no link");
        var atendida = await api.PostAsync(Recuperacion, new { correo = cuenta.Correo });
        var token = consola.TomarToken();
        var fila = await LeerFilaAsync(conexion, cuenta);
        var limitada = await api.PostAsync(Recuperacion, new { correo = cuenta.Correo });
        Verificar(new[] { desconocida, deInactiva, otroCasing, atendida, limitada }
            .All(r => r == (202, CuerpoAceptado, "no-store")), "recovery: all five requests answer the same 202, body and no-store");
        Verificar(consola.Enlaces.IsEmpty && await LeerFilaAsync(conexion, cuenta) == fila,
            "recovery: a throttled request delivers no link and keeps the stored token");
        Verificar(token is not null && consola.UltimoEnlace == "https://web.example.test/restablecer-contrasena?token=" + token,
            "recovery: in Development the console shows <Correos:UrlWeb>/restablecer-contrasena?token=<43 base64url characters>");

        // ---------- S5: solo el hash, vence a los 30 minutos ----------
        Verificar(fila!.Hash == Hash(token!) && fila.Hash != token && fila.Usado is null &&
            fila.Vence - fila.Creado == TimeSpan.FromMinutes(30), "recovery: the database stores only the SHA-256 of the token, expiring after 30 minutes");
        foreach (var correo in new[] { "", "no-es-correo" })
        {
            var invalida = await api.PostAsync(Recuperacion, new { correo });
            Verificar(invalida.Estado == 400 && invalida.Cuerpo.Contains("\"errors\""), "recovery: an invalid email gets the existing validation response");
        }
        var sinHttps = await api.PostAsync(Recuperacion, new { correo = cuenta.Correo }, sinHttps: true);
        Verificar(sinHttps.Estado == 400 && sinHttps.Cuerpo.Contains("httpsRequerido"), "recovery: plain HTTP is rejected");

        // ---------- S5: intervalo exacto de 1 minuto y reemplazo del anterior ----------
        var creado = fila.Creado;
        reloj.Definir(creado.AddMinutes(1).AddTicks(-10));
        await api.PostAsync(Recuperacion, new { correo = cuenta.Correo });
        Verificar(consola.Enlaces.IsEmpty && await LeerFilaAsync(conexion, cuenta) == fila,
            "recovery: one microsecond before 1 minute the request is still throttled");
        reloj.Definir(creado.AddMinutes(1));
        await api.PostAsync(Recuperacion, new { correo = cuenta.Correo });
        var segundo = consola.TomarToken();
        var filaSegunda = await LeerFilaAsync(conexion, cuenta);
        Verificar(segundo is not null && segundo != token && filaSegunda!.Hash == Hash(segundo),
            "recovery: at exactly 1 minute a new token replaces the previous one (one row per user)");
        Verificar(await RestablecerAsync(api, token!, "otra-clave-superada") == (400, CuerpoEnlaceInvalido),
            "recovery: a superseded token answers enlaceInvalido");
        Verificar(await RestablecerAsync(api, new string('A', 43), "otra-clave-superada") == (400, CuerpoEnlaceInvalido),
            "recovery: an unknown token answers the same enlaceInvalido");

        // ---------- Entrada inválida: validación existente y el token no se consume ----------
        foreach (var cuerpo in new object[] { new { token = segundo, contrasenaNueva = "1234567" },
            new { token = segundo, contrasenaNueva = new string('c', 256) }, new { token = segundo }, new { contrasenaNueva = "clave-valida" } })
        {
            var invalida = await api.PostAsync(Restablecimiento, cuerpo);
            Verificar(invalida.Estado == 400 && invalida.Cuerpo.Contains("\"errors\""), "recovery: an invalid reset body gets the validation response");
        }
        Verificar(await LeerFilaAsync(conexion, cuenta) == filaSegunda, "recovery: invalid input does not consume the token");

        // ---------- Falla después de escribir y antes del commit: nada cambia ----------
        var antes = await LeerUsuarioAsync(conexion, cuenta);
        fallo.Armado = true;
        var fallida = await api.PostAsync(Restablecimiento, new { token = segundo, contrasenaNueva = "clave-que-falla" });
        Verificar(fallo.Disparos == 1 && fallida.Estado == 500 && fallida.Cuerpo.Contains("autenticacionNoDisponible"),
            "recovery: a failure injected after the reset writes answers the sanitized 500");
        Verificar(await LeerUsuarioAsync(conexion, cuenta) == antes && await LeerFilaAsync(conexion, cuenta) == filaSegunda,
            "recovery: that failure rolls back the password hash, the version and the token consumption together");
        reloj.Definir(filaSegunda!.Creado.AddMinutes(2));
        fallo.Armado = true;
        var pedidoFallido = await api.PostAsync(Recuperacion, new { correo = cuenta.Correo });
        Verificar(fallo.Disparos == 2 && pedidoFallido == (202, CuerpoAceptado, "no-store") && consola.Enlaces.IsEmpty &&
            await LeerFilaAsync(conexion, cuenta) == filaSegunda,
            "recovery: a failure injected after writing a new token answers the same 202, keeps the previous one and delivers no link");
        Verificar(api.Registros.Any(m => m.Contains(nameof(IOException))) &&
            !api.Registros.Any(m => m.Contains("Falla inyectada") || m.Contains(cuenta.Correo)),
            "recovery: that failed save logs the exception type without its message or the email");

        // ---------- S6: una entrega que falla tampoco cambia la respuesta ni deja datos en los registros ----------
        var envioCaido = new EnvioQueFalla();
        await using (var sinEnvio = await Api.CrearAsync(conexion, "Development", reloj, envioCaido))
        {
            var sinEntrega = await CrearCuentaAsync(conexion, contrasena, RolIngreso.Pasajero);
            var respuesta = await sinEnvio.PostAsync(Recuperacion, new { correo = sinEntrega.Correo });
            var enlace = envioCaido.Enlace?.AbsoluteUri ?? "";
            var tokenPerdido = enlace.Split("?token=")[^1];
            Verificar(respuesta == (202, CuerpoAceptado, "no-store") && tokenPerdido.Length == 43,
                "recovery: a failing delivery answers the same 202, body and no-store");
            Verificar(sinEnvio.Registros.Any(m => m.Contains(nameof(InvalidOperationException))) &&
                !sinEnvio.Registros.Any(m => m.Contains(tokenPerdido) || m.Contains(enlace) || m.Contains(sinEntrega.Correo)) &&
                !consola.Resto.Contains(tokenPerdido) && !consola.Resto.Contains(sinEntrega.Correo),
                "recovery: that failed delivery logs the exception type and no token, link or email");
        }

        // ---------- S5 + S8: restablecimiento un microsegundo antes de vencer; sesiones cerradas ----------
        reloj.Definir(filaSegunda.Vence.AddTicks(-10));
        commits.Reiniciar();
        Verificar(await RestablecerAsync(api, segundo!, "clave-nueva-1") == (204, ""), "recovery: one microsecond before 30 minutes the reset answers 204");
        Verificar(commits.UnaSolaTransaccion, "recovery: a successful reset writes in one transaction with exactly one commit");
        var despues = await LeerUsuarioAsync(conexion, cuenta);
        Verificar(despues.Hash != antes.Hash && !despues.Hash.Contains("clave-nueva-1") && despues.Version == antes.Version + 1 &&
            (await LeerFilaAsync(conexion, cuenta))!.Usado is not null, "recovery: the hash changes, the version increments once and the token is consumed");
        Verificar(await api.IdentidadAsync(sesion) == (401, "Bearer") && await api.IdentidadAsync(anterior) == (401, "Bearer"),
            "recovery: JWTs issued before the reset, with or without the version claim, get the existing 401");
        Verificar((await api.PostAsync("/api/autenticacion/ingreso", new { correo = cuenta.Correo, contrasena })).Estado == 401,
            "recovery: the previous password no longer logs in");
        var nueva = await IngresarAsync(api, cuenta.Correo, "clave-nueva-1");
        Verificar(await api.IdentidadAsync(nueva) == (200, ""), "recovery: a new login with the new password works");
        Verificar(await RestablecerAsync(api, segundo!, "clave-nueva-2") == (400, CuerpoEnlaceInvalido) &&
            await LeerUsuarioAsync(conexion, cuenta) == despues, "recovery: a used token answers enlaceInvalido and changes nothing");

        // ---------- Vencimiento exacto ----------
        var vencida = await CrearCuentaAsync(conexion, contrasena, RolIngreso.Cobrador);
        await api.PostAsync(Recuperacion, new { correo = vencida.Correo });
        var tokenVencido = consola.TomarToken()!;
        var antesVencida = await LeerUsuarioAsync(conexion, vencida);
        reloj.Definir((await LeerFilaAsync(conexion, vencida))!.Vence);
        Verificar(await RestablecerAsync(api, tokenVencido, "clave-tarde-1") == (400, CuerpoEnlaceInvalido) &&
            await LeerUsuarioAsync(conexion, vencida) == antesVencida, "recovery: at exactly 30 minutes the token is expired");

        // ---------- Cuenta desactivada después de pedir; todos los roles ----------
        foreach (var rol in Enum.GetValues<RolIngreso>())
        {
            var deRol = await CrearCuentaAsync(conexion, contrasena, rol);
            await api.PostAsync(Recuperacion, new { correo = deRol.Correo });
            var tokenRol = consola.TomarToken()!;
            var previo = await LeerUsuarioAsync(conexion, deRol);
            await ActivarAsync(conexion, deRol, false);
            Verificar(await RestablecerAsync(api, tokenRol, "clave-inactiva") == (400, CuerpoEnlaceInvalido) &&
                await LeerUsuarioAsync(conexion, deRol) == previo, $"recovery: a {rol} deactivated after requesting cannot reset");
            await ActivarAsync(conexion, deRol, true);
            commits.Reiniciar();
            Verificar(await RestablecerAsync(api, tokenRol, "clave-de-rol-1") == (204, "") && commits.UnaSolaTransaccion,
                $"recovery: a {rol} can reset the password, with exactly one commit");
            var ingreso = await IngresarAsync(api, deRol.Correo, "clave-de-rol-1");
            // Vendedor no tiene ruta de prueba: se comprueba que la sesión autentica y que el token lleva el rol.
            var sonda = rol == RolIngreso.Vendedor
                ? await api.IdentidadAsync(ingreso)
                : await api.GetAsync("/api/autenticacion/prueba-" + rol.ToString().ToLowerInvariant(), ingreso);
            Verificar(sonda == (200, "") && new JwtSecurityTokenHandler().ReadJwtToken(ingreso).Claims.Any(c => c.Value == rol.ToString()),
                $"recovery: the new {rol} session keeps its role");
        }

        // ---------- Concurrencia: primeros pedidos (sin fila), pedidos con fila y restablecimientos ----------
        for (var ronda = 0; ronda < 5; ronda++)
        {
            var paralela = await CrearCuentaAsync(conexion, contrasena, RolIngreso.Pasajero);
            foreach (var tanda in new[] { "first", "repeated" })
            {
                consola.Enlaces.Clear();
                var pedidos = await Task.WhenAll(Enumerable.Range(0, 8)
                    .Select(_ => api.PostAsync(Recuperacion, new { correo = paralela.Correo })));
                var enlaces = consola.Enlaces.Count;
                var unico = consola.TomarToken();
                Verificar(pedidos.All(r => r == (202, CuerpoAceptado, "no-store")) && enlaces == 1 && unico is not null &&
                    (await LeerFilaAsync(conexion, paralela))!.Hash == Hash(unico),
                    $"recovery round {ronda}: 8 concurrent {tanda} requests all answer 202 and leave one valid token");
                if (tanda == "first") reloj.Definir((await LeerFilaAsync(conexion, paralela))!.Creado.AddMinutes(1));
                else
                {
                    var previa = await LeerUsuarioAsync(conexion, paralela);
                    commits.Reiniciar();
                    var resultados = await Task.WhenAll(Enumerable.Range(0, 8)
                        .Select(i => RestablecerAsync(api, unico!, $"clave-paralela-{i}")));
                    Verificar(commits.UnaSolaTransaccion, $"recovery round {ronda}: those 8 resets commit exactly once");
                    var ganadora = Array.FindIndex(resultados, r => r == (204, ""));
                    Verificar(resultados.Count(r => r == (204, "")) == 1 && resultados.Count(r => r == (400, CuerpoEnlaceInvalido)) == 7 &&
                        (await LeerUsuarioAsync(conexion, paralela)).Version == previa.Version + 1,
                        $"recovery round {ronda}: of 8 concurrent resets with one token exactly one succeeds");
                    await IngresarAsync(api, paralela.Correo, $"clave-paralela-{ganadora}");
                }
            }
        }

        // ---------- S8: ingresos con la contraseña anterior mientras se restablece; ningún token obtenido sobrevive ----------
        var ingresosAceptados = 0;
        for (var ronda = 0; ronda < 10; ronda++)
        {
            var carrera = await CrearCuentaAsync(conexion, contrasena, RolIngreso.Pasajero);
            consola.Enlaces.Clear();
            await api.PostAsync(Recuperacion, new { correo = carrera.Correo });
            var tokenCarrera = consola.TomarToken()!;
            var ingresos = Enumerable.Range(0, 8).Select(async i =>
            {
                await Task.Delay(i * 12);
                return await api.PostAsync("/api/autenticacion/ingreso", new { correo = carrera.Correo, contrasena });
            }).ToArray();
            var cambio = RestablecerAsync(api, tokenCarrera, "clave-carrera-1");
            var respuestas = await Task.WhenAll(ingresos);
            var cambiado = await cambio;
            var tokens = respuestas.Where(r => r.Estado == 200)
                .Select(r => JsonDocument.Parse(r.Cuerpo).RootElement.GetProperty("token").GetString()!).ToArray();
            var identidades = await Task.WhenAll(tokens.Select(api.IdentidadAsync));
            ingresosAceptados += tokens.Length;
            Verificar(cambiado == (204, "") && respuestas.All(r => r.Estado is 200 or 401) &&
                identidades.All(r => r == (401, "Bearer")),
                $"recovery race round {ronda}: every old-password login that answered 200 has its token rejected after the reset");
        }
        Verificar(ingresosAceptados > 0, "recovery: the race rounds did issue tokens with the old password");

        // ---------- S7: el token crudo no queda en la base, en los registros ni en otra salida ----------
        await using (var contexto = Crear(conexion))
            Verificar(!await contexto.CorreosSalientes.AsNoTracking().AnyAsync(c => c.Cuerpo.Contains("restablecer-contrasena")),
                "recovery: no recovery link is stored in correo_saliente");
        Verificar(consola.Tokens.Count > 5 && consola.Tokens.All(t => !api.Registros.Any(m => m.Contains(t)) && !consola.Resto.Contains(t)),
            "recovery: no raw token appears in application logs or other console output");

        // ---------- S7: fuera de Development responde 503 sin tocar la base ni escribir enlaces ----------
        foreach (var entorno in new[] { "Production", "PurchaseTests", "Staging" })
        {
            var comandos = new ContadorComandos();
            await using var externa = await Api.CrearAsync(conexion, entorno, reloj, null, comandos);
            consola.Enlaces.Clear();
            var pedido = await externa.PostAsync(Recuperacion, new { correo = cuenta.Correo });
            var cambio = await externa.PostAsync(Restablecimiento, new { token = segundo, contrasenaNueva = "clave-fuera-1" });
            Verificar(pedido == (503, CuerpoNoDisponible, "no-store") && cambio == (503, CuerpoNoDisponible, "no-store") &&
                comandos.Total == 0 && consola.Enlaces.IsEmpty,
                $"recovery: in {entorno} both endpoints answer 503 with no database command and no link");
        }
    }

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static async Task<(int Estado, string Cuerpo)> RestablecerAsync(Api api, string token, string contrasenaNueva)
    {
        var respuesta = await api.PostAsync(Restablecimiento, new { token, contrasenaNueva });
        return (respuesta.Estado, respuesta.Cuerpo);
    }

    private static async Task<string> IngresarAsync(Api api, string correo, string contrasena)
    {
        var respuesta = await api.PostAsync("/api/autenticacion/ingreso", new { correo, contrasena });
        Verificar(respuesta.Estado == 200, "recovery: login answers 200");
        return JsonDocument.Parse(respuesta.Cuerpo).RootElement.GetProperty("token").GetString()!;
    }

    // Token con la forma emitida antes de FIN-044: válido y sin claim de versión.
    private static string SinVersion(string sub) => new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(Emisor, Audiencia,
        [new Claim(JwtRegisteredClaimNames.Sub, sub), new Claim(ClaimTypes.Role, "Pasajero")], null, DateTime.UtcNow.AddHours(1),
        new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(ClaveJwt)), SecurityAlgorithms.HmacSha256)));

    private static BerrutiDbContext Crear(string conexion) =>
        new(new DbContextOptionsBuilder<BerrutiDbContext>().UseMySQL(conexion).Options);

    private static async Task<Cuenta> LeerCuentaAsync(string conexion, string correo, string contrasena)
    {
        await using var contexto = Crear(conexion);
        var usuario = await contexto.Usuarios.AsNoTracking().SingleAsync(u => u.Correo == correo);
        return new(usuario.Identificador, usuario.IdentificadorPublico, usuario.Correo, contrasena);
    }

    private static async Task<Cuenta> CrearCuentaAsync(string conexion, string contrasena, RolIngreso rol)
    {
        await using var contexto = Crear(conexion);
        var cuentas = new CuentasRepository(contexto, new ContadoresRepository(contexto, new Correlativo()), new PasswordHasher<Usuario>());
        var guardado = await cuentas.BuscarRolAsync(rol) ?? await cuentas.CrearRolAsync(rol);
        var usuario = await cuentas.CrearUsuarioAsync("Recupera", $"rec-{Guid.NewGuid():N}@example.invalid", contrasena, guardado.Identificador);
        return new(usuario.Identificador, usuario.IdentificadorPublico, usuario.Correo, contrasena);
    }

    private static async Task ActivarAsync(string conexion, Cuenta cuenta, bool activo)
    {
        await using var contexto = Crear(conexion);
        await contexto.Usuarios.Where(u => u.Identificador == cuenta.Id).ExecuteUpdateAsync(c => c.SetProperty(u => u.Activo, activo));
    }

    private sealed record Fila(string Hash, DateTime Creado, DateTime Vence, DateTime? Usado);

    private static async Task<Fila?> LeerFilaAsync(string conexion, Cuenta cuenta)
    {
        await using var contexto = Crear(conexion);
        await contexto.Database.OpenConnectionAsync();
        await using var comando = Comando(contexto,
            "SELECT token_hash, creado_utc, vence_utc, usado_utc FROM recuperacion_contrasena WHERE usuario_id = @id", cuenta.Id);
        await using var lector = await comando.ExecuteReaderAsync();
        if (!await lector.ReadAsync()) return null;
        DateTime Utc(int i) => DateTime.SpecifyKind(lector.GetDateTime(i), DateTimeKind.Utc);
        var fila = new Fila(lector.GetString(0), Utc(1), Utc(2), lector.IsDBNull(3) ? null : Utc(3));
        Verificar(!await lector.ReadAsync(), "recovery: at most one row per user");
        return fila;
    }

    private static async Task<(string Hash, int Version)> LeerUsuarioAsync(string conexion, Cuenta cuenta)
    {
        await using var contexto = Crear(conexion);
        await contexto.Database.OpenConnectionAsync();
        await using var comando = Comando(contexto, "SELECT contrasena, version_credencial FROM usuario WHERE usuario_id = @id", cuenta.Id);
        await using var lector = await comando.ExecuteReaderAsync();
        await lector.ReadAsync();
        return (lector.GetString(0), lector.GetInt32(1));
    }

    private static DbCommand Comando(BerrutiDbContext contexto, string sql, string id)
    {
        var comando = contexto.Database.GetDbConnection().CreateCommand();
        comando.CommandText = sql;
        var parametro = comando.CreateParameter();
        parametro.ParameterName = "@id";
        parametro.Value = id;
        comando.Parameters.Add(parametro);
        return comando;
    }

    private static void Verificar(bool condicion, string afirmacion)
    {
        if (!condicion) throw new HarnessFailure(afirmacion);
        if (!afirmacion.EndsWith("login answers 200") && !afirmacion.EndsWith("at most one row per user"))
            Console.WriteLine($"PASS: {afirmacion}");
    }

    // La API real (controllers, autenticación JWT y límite HTTPS) sobre la base de pruebas. El entorno de la app decide la
    // recuperación; la conexión se valida siempre como PurchaseTests.
    private sealed class Api : IAsyncDisposable
    {
        private readonly WebApplication _app;
        private readonly HttpClient _http;
        public ConcurrentQueue<string> Registros { get; }

        private Api(WebApplication app, ConcurrentQueue<string> registros)
        {
            _app = app;
            Registros = registros;
            _http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        }

        public static async Task<Api> CrearAsync(string conexion, string entorno, TimeProvider reloj, IEnvioRecuperacion? envio,
            params IInterceptor[] interceptores)
        {
            var registros = new ConcurrentQueue<string>();
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = entorno });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Logging.SetMinimumLevel(LogLevel.Trace);
            builder.Logging.AddProvider(new RegistrosEnMemoria(registros));
            builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.None);
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Berruti"] = conexion, ["Jwt:Key"] = ClaveJwt, ["Jwt:Issuer"] = Emisor,
                ["Jwt:Audience"] = Audiencia, ["Correos:UrlWeb"] = "https://web.example.test"
            });
            builder.Services.AgregarAutenticacionLocal(builder.Configuration, new EntornoBase());
            builder.Services.AddSingleton(ParametrosCorreos.Desde(builder.Configuration));
            builder.Services.AddSingleton(reloj);
            if (envio is not null) builder.Services.AddSingleton(envio);
            if (interceptores.Length > 0)
                builder.Services.ConfigureDbContext<BerrutiDbContext>(o => o.AddInterceptors(interceptores));
            builder.Services.AddControllers().AddApplicationPart(typeof(AuthenticationController).Assembly)
                .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(
                    new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false)));
            var app = builder.Build();
            app.Use((contexto, siguiente) =>
            {
                if (!contexto.Request.Headers.ContainsKey("X-Prueba-Sin-Https")) contexto.Request.Scheme = "https";
                return siguiente(contexto);
            });
            app.UseMiddleware<LimiteAutenticacion>();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            await app.StartAsync();
            return new Api(app, registros);
        }

        public async Task<(int Estado, string Cuerpo, string Cache)> PostAsync(string ruta, object cuerpo, bool sinHttps = false)
        {
            using var pedido = new HttpRequestMessage(HttpMethod.Post, ruta) { Content = JsonContent.Create(cuerpo) };
            if (sinHttps) pedido.Headers.Add("X-Prueba-Sin-Https", "1");
            using var respuesta = await _http.SendAsync(pedido);
            return ((int)respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync(),
                respuesta.Headers.CacheControl?.ToString() ?? "");
        }

        public async Task<(int Estado, string Autenticar)> GetAsync(string ruta, string token)
        {
            using var pedido = new HttpRequestMessage(HttpMethod.Get, ruta);
            pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var respuesta = await _http.SendAsync(pedido);
            return ((int)respuesta.StatusCode, respuesta.Headers.WwwAuthenticate.ToString());
        }

        public Task<(int Estado, string Autenticar)> IdentidadAsync(string token) => GetAsync("/api/autenticacion/identidad", token);

        public async ValueTask DisposeAsync()
        {
            _http.Dispose();
            await _app.DisposeAsync();
        }
    }

    private sealed class EntornoBase : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "PurchaseTests";
        public string ApplicationName { get; set; } = "MySqlPurchase";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    // Aparta las líneas con enlaces (para no imprimir tokens) y deja pasar el resto.
    private sealed class CapturaConsola(TextWriter destino, CapturaConsola? principal = null) : TextWriter
    {
        private readonly object _candado = new();
        private readonly StringBuilder _resto = new();
        public ConcurrentQueue<string> Enlaces { get; } = new();
        public ConcurrentBag<string> Tokens { get; } = new();
        public string UltimoEnlace { get; private set; } = "";
        public string Resto { get { lock (_candado) return _resto.ToString(); } }
        public override Encoding Encoding => destino.Encoding;

        public override void WriteLine(string? linea) => Recibir(linea ?? "");
        public override void Write(string? texto) => Recibir(texto ?? "");
        public override void Write(char caracter) => destino.Write(caracter);

        private void Recibir(string linea)
        {
            var enlace = Regex.Match(linea, @"https?://\S*restablecer-contrasena\S*");
            var objetivo = principal ?? this;
            if (enlace.Success)
            {
                objetivo.Enlaces.Enqueue(enlace.Value);
                return;
            }
            lock (objetivo._candado) objetivo._resto.AppendLine(linea);
            destino.WriteLine(linea);
        }

        // Token del único enlace pendiente; null si no hay exactamente un enlace con el formato esperado.
        public string? TomarToken()
        {
            if (Enlaces.Count != 1 || !Enlaces.TryDequeue(out var enlace)) { Enlaces.Clear(); return null; }
            var token = Regex.Match(enlace, @"\?token=([A-Za-z0-9_-]{43})$");
            if (!token.Success) return null;
            UltimoEnlace = enlace;
            Tokens.Add(token.Groups[1].Value);
            return token.Groups[1].Value;
        }
    }

    private sealed class RegistrosEnMemoria(ConcurrentQueue<string> registros) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoria) => this;
        public IDisposable? BeginScope<TState>(TState estado) where TState : notnull => null;
        public bool IsEnabled(LogLevel nivel) => true;
        public void Log<TState>(LogLevel nivel, EventId evento, TState estado, Exception? error, Func<TState, Exception?, string> formato) =>
            registros.Enqueue(formato(estado, error) + error);
        public void Dispose() { }
    }

    // Corta después de que EF ejecutó los INSERT/UPDATE y antes del commit.
    private sealed class FalloDespuesDeGuardar : SaveChangesInterceptor
    {
        public bool Armado { get; set; }
        public int Disparos { get; private set; }

        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData datos, int resultado,
            CancellationToken cancelacion = default)
        {
            if (!Armado) return new(resultado);
            Armado = false;
            Disparos++;
            throw new IOException("Falla inyectada después de guardar y antes del commit.");
        }
    }

    // Falla con el destinatario y el enlace en el mensaje: ninguno puede llegar a los registros.
    private sealed class EnvioQueFalla : IEnvioRecuperacion
    {
        public Uri? Enlace { get; private set; }

        public Task EnviarAsync(string destinatario, Uri enlace)
        {
            Enlace = enlace;
            throw new InvalidOperationException($"{destinatario} {enlace.AbsoluteUri}");
        }
    }

    // Un restablecimiento partido en dos transacciones deja dos commits, o una escritura confirmada por su cuenta.
    private sealed class ContadorCommits : DbCommandInterceptor, IDbTransactionInterceptor
    {
        private int _commits;
        private int _sueltas;
        public bool UnaSolaTransaccion => Volatile.Read(ref _commits) == 1 && Volatile.Read(ref _sueltas) == 0;

        public void Reiniciar()
        {
            _commits = 0;
            _sueltas = 0;
        }

        public void TransactionCommitted(DbTransaction transaccion, TransactionEndEventData datos) =>
            Interlocked.Increment(ref _commits);

        public Task TransactionCommittedAsync(DbTransaction transaccion, TransactionEndEventData datos,
            CancellationToken cancelacion = default)
        {
            Interlocked.Increment(ref _commits);
            return Task.CompletedTask;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand comando, CommandEventData datos,
            InterceptionResult<DbDataReader> resultado, CancellationToken cancelacion = default)
        {
            Revisar(comando);
            return new(resultado);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand comando, CommandEventData datos,
            InterceptionResult<int> resultado, CancellationToken cancelacion = default)
        {
            Revisar(comando);
            return new(resultado);
        }

        private void Revisar(DbCommand comando)
        {
            if (comando.Transaction is null &&
                Regex.IsMatch(comando.CommandText, @"^\s*(INSERT|UPDATE|DELETE)\b", RegexOptions.Multiline))
                Interlocked.Increment(ref _sueltas);
        }
    }

    private sealed class ContadorComandos : DbCommandInterceptor, IDbConnectionInterceptor
    {
        private int _total;
        public int Total => Volatile.Read(ref _total);

        public InterceptionResult ConnectionOpening(DbConnection conexion, ConnectionEventData datos, InterceptionResult resultado)
        {
            Interlocked.Increment(ref _total);
            return resultado;
        }

        public ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection conexion, ConnectionEventData datos,
            InterceptionResult resultado, CancellationToken cancelacion = default)
        {
            Interlocked.Increment(ref _total);
            return new(resultado);
        }
    }
}
