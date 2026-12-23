using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using API_Berruti.Controllers;
using API_Berruti.Security.Authentication;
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
