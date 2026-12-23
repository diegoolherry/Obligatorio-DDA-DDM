using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using API_Berruti.Controllers;
using API_Berruti.DTOs.Authentication;
using API_Berruti.Models.Authentication;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Security.Authentication;
using API_Berruti.Services.Authentication;
using API_Berruti.Services.Correos;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// FIN-044: recuperación de contraseña sin base de datos. La conexión configurada no puede autenticar: cualquier acceso
// a la base terminaría en 500, así que un 503 o un 400 demuestran que no se la tocó.
static class RecuperacionChecks
{
    // S6: un fallo al guardar o entregar solo puede ocurrir con una cuenta existente, así que no cambia la respuesta. La
    // búsqueda de la cuenta queda fuera: si la base entera no responde, falla igual para cualquier correo.
    public static async Task FallosDelPedidoAsync(Action<bool, string> prueba)
    {
        const string correo = "persona@example.invalid";
        foreach (var fallo in new[] { "busqueda", "guardado", "entrega" })
        {
            var doble = new DobleRecuperacion(correo, fallo);
            var registros = new List<string>();
            var servicios = new ServiceCollection().AddSingleton<ICuentasRepository>(doble)
                .AddSingleton<IRecuperacionRepository>(doble).AddSingleton<IEnvioRecuperacion>(doble)
                .AddSingleton(ParametrosCorreos.Desde(new ConfigurationBuilder().Build())).AddSingleton(TimeProvider.System)
                .AddLogging(l => l.AddProvider(new Registro(registros)));
            await using var proveedor = servicios.BuildServiceProvider();
            var servicio = ActivatorUtilities.CreateInstance<RecuperacionService>(proveedor);
            Exception? propagado = null;
            try { await servicio.SolicitarAsync(new SolicitudRecuperacionDto { Correo = correo }); }
            catch (Exception error) { propagado = error; }
            if (fallo == "busqueda")
                prueba(propagado is IOException && registros.Count == 0, "FIN-044 pedido: un fallo al buscar la cuenta se propaga");
            else
                prueba(propagado is null && registros.Count == 1 && registros[0].Contains(nameof(IOException)) &&
                    !registros[0].Contains("secreto") && !registros[0].Contains(correo) && !registros[0].Contains("token="),
                    $"FIN-044 pedido: un fallo de {fallo} no se propaga y solo registra el tipo de la excepción");
        }
    }

    private sealed class DobleRecuperacion(string correo, string fallo)
        : ICuentasRepository, IRecuperacionRepository, IEnvioRecuperacion
    {
        private void Fallar(string paso, string detalle = "")
        {
            if (fallo == paso) throw new IOException($"secreto {correo} {detalle}");
        }

        public Task<Usuario?> BuscarPorCorreoAsync(string buscado)
        {
            Fallar("busqueda");
            return Task.FromResult<Usuario?>(new Usuario { Identificador = "US-1", Correo = correo, Activo = true });
        }

        public Task<bool> GuardarAsync(string usuarioId, string tokenHash, DateTime ahoraUtc, TimeSpan vigencia, TimeSpan intervalo)
        {
            Fallar("guardado", tokenHash);
            return Task.FromResult(true);
        }

        public Task EnviarAsync(string destinatario, Uri enlace)
        {
            Fallar("entrega", enlace.AbsoluteUri);
            return Task.CompletedTask;
        }

        public Task<bool> RestablecerAsync(string tokenHash, string contrasenaNueva, DateTime ahoraUtc) => throw new NotSupportedException();
        public Task<Rol> CrearRolAsync(RolIngreso nombre) => throw new NotSupportedException();
        public Task<Rol?> BuscarRolAsync(RolIngreso nombre) => throw new NotSupportedException();
        public Task<Usuario> CrearUsuarioAsync(string nombre, string correo, string contrasena, string rolId) => throw new NotSupportedException();
        public Task<Usuario?> BuscarPorIdAsync(string usuarioId) => throw new NotSupportedException();
        public Task<string[]> ConsultarRolesAsync(string usuarioId) => throw new NotSupportedException();
    }

    private sealed class Registro(List<string> registros) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoria) => this;
        public IDisposable? BeginScope<TState>(TState estado) where TState : notnull => null;
        public bool IsEnabled(LogLevel nivel) => true;
        public void Log<TState>(LogLevel nivel, EventId evento, TState estado, Exception? error, Func<TState, Exception?, string> formato) =>
            registros.Add(formato(estado, error) + error);
        public void Dispose() { }
    }

    public static async Task HttpSinBaseAsync(Action<bool, string> prueba, IConfiguration configuracion)
    {
        const string noDisponible = "{\"codigo\":\"recuperacionNoDisponible\",\"mensaje\":\"La recuperación de contraseña no está disponible en este entorno.\"}";
        foreach (var entorno in new[] { "Production", "Staging", "AuthenticationTests", "Development" })
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = entorno });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Configuration.AddConfiguration(configuracion);
            builder.Services.AgregarAutenticacionLocal(builder.Configuration, new Entorno());
            builder.Services.AddSingleton(API_Berruti.Services.Correos.ParametrosCorreos.Desde(builder.Configuration));
            builder.Services.AddControllers().AddApplicationPart(typeof(AuthenticationController).Assembly);
            await using var app = builder.Build();
            app.Use((contexto, siguiente) => { contexto.Request.Scheme = "https"; return siguiente(contexto); });
            app.UseMiddleware<LimiteAutenticacion>();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            await app.StartAsync();
            using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
            async Task<(int, string, string)> Post(string ruta, object cuerpo)
            {
                using var respuesta = await http.PostAsJsonAsync("/api/autenticacion/" + ruta, cuerpo);
                return ((int)respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync(),
                    respuesta.Headers.CacheControl?.ToString() ?? "");
            }
            if (entorno != "Development")
            {
                prueba(await Post("recuperacion", new { correo = "a@example.invalid" }) == (503, noDisponible, "no-store") &&
                    await Post("restablecimiento", new { token = "x", contrasenaNueva = "clave-valida" }) == (503, noDisponible, "no-store"),
                    $"FIN-044 {entorno}: recuperacion y restablecimiento responden 503 recuperacionNoDisponible sin tocar la base");
                continue;
            }
            foreach (var (ruta, cuerpo, errores) in new (string, object, string[])[]
            {
                ("recuperacion", new { }, ["El correo es obligatorio.", "El correo no es válido."]),
                ("recuperacion", new { correo = "no-es-correo" }, ["El correo no es válido."]),
                ("restablecimiento", new { }, ["El token es obligatorio.", "La contraseña es obligatoria.", "La contraseña debe tener entre 8 y 255 caracteres."]),
                ("restablecimiento", new { token = "x", contrasenaNueva = "1234567" }, ["La contraseña debe tener entre 8 y 255 caracteres."]),
                ("restablecimiento", new { token = "x", contrasenaNueva = new string('c', 256) }, ["La contraseña debe tener entre 8 y 255 caracteres."])
            })
            {
                var (estado, texto, cache) = await Post(ruta, cuerpo);
                var observados = estado != 400 ? [] : JsonDocument.Parse(texto).RootElement.GetProperty("errors").EnumerateObject()
                    .SelectMany(p => p.Value.EnumerateArray().Select(v => v.GetString()!)).Order().ToArray();
                prueba(estado == 400 && cache == "no-store" && observados.SequenceEqual(errores.Order()),
                    $"FIN-044 {ruta}: entrada inválida recibe la validación existente ({string.Join(" ", errores)})");
            }
        }
    }
}
