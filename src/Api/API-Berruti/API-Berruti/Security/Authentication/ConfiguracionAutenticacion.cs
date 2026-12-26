using System.Globalization;
using System.Security.Claims;
using API_Berruti.Data;
using API_Berruti.Models.Authentication;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Services.Authentication;
using API_Berruti.Services.Correos;
using API_Berruti.Services.Identifiers;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using MySql.Data.MySqlClient;

namespace API_Berruti.Security.Authentication;

public static class ConfiguracionAutenticacion
{
    public static MySqlConnectionStringBuilder ValidarConexion(string? cadena, string entorno)
    {
        if (string.IsNullOrWhiteSpace(cadena)) throw new InvalidOperationException();
        var conexion = new MySqlConnectionStringBuilder(cadena);
        // FIN-024: el despliegue (Production) acepta una base remota administrada con usuario propio de la aplicación.
        // Sin distinguir mayúsculas, igual que IHostEnvironment.IsProduction().
        if (string.Equals(entorno, Environments.Production, StringComparison.OrdinalIgnoreCase))
        {
            // MySQL ignora los espacios finales del usuario: 'root ' también es root.
            if (string.IsNullOrWhiteSpace(conexion.UserID) ||
                string.Equals(conexion.UserID.Trim(), "root", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(conexion.Password))
                throw new InvalidOperationException();
            return Endurecer(conexion, conexionSegundos: 15, comandoSegundos: 30);
        }
        var local = conexion.Server is "localhost" or "127.0.0.1" or "::1";
        var pareja = entorno == "Development" && conexion.Database == "berrutilocal" && conexion.UserID == "berruti_app" ||
            entorno == "AuthenticationTests" && conexion.Database == "berrutiauthtests" && conexion.UserID == "berruti_test" ||
            entorno == "PurchaseTests" && conexion.Database == "berruticomprastests" && conexion.UserID == "berruti_purchase_test";
        if (!local || !pareja || conexion.Port != 3306 || string.IsNullOrWhiteSpace(conexion.Password))
            throw new InvalidOperationException();
        return Endurecer(conexion, conexionSegundos: 3, comandoSegundos: 5);
    }

    private static MySqlConnectionStringBuilder Endurecer(MySqlConnectionStringBuilder conexion,
        uint conexionSegundos, uint comandoSegundos)
    {
        conexion.PersistSecurityInfo = false;
        conexion.AllowLoadLocalInfile = false;
        conexion.ConnectionTimeout = conexionSegundos;
        conexion.DefaultCommandTimeout = comandoSegundos;
        return conexion;
    }

    public static IServiceCollection AgregarAutenticacionLocal(this IServiceCollection servicios,
        IConfiguration configuracion, IHostEnvironment entorno)
    {
        servicios.AddSingleton(TimeProvider.System);
        servicios.AddDbContext<BerrutiDbContext>(opciones =>
        {
            var conexion = ValidarConexion(configuracion.GetConnectionString("Berruti"), entorno.EnvironmentName);
            opciones.UseMySQL(conexion.ConnectionString);
            opciones.AddInterceptors(new EsperaBloqueoInterceptor());
            opciones.EnableSensitiveDataLogging(false);
        });
        servicios.AddScoped<ICorrelativo, Correlativo>();
        servicios.AddScoped<IContadoresRepository, ContadoresRepository>();
        servicios.AddScoped<ICuentasRepository, CuentasRepository>();
        // Hash con sal y costo de ASP.NET Core Identity; solo se registra el hasher, no el sistema de usuarios de Identity.
        servicios.AddSingleton<IPasswordHasher<Usuario>, PasswordHasher<Usuario>>();
        servicios.AddSingleton(new EmisorJwt(configuracion));
        servicios.AddScoped<IAutenticacionService, AutenticacionService>();
        // FIN-044: recuperación de contraseña e invalidación de sesiones.
        servicios.AddScoped<IVersionesCredencialRepository, VersionesCredencialRepository>();
        servicios.AddScoped<IRecuperacionRepository, RecuperacionRepository>();
        servicios.AddScoped<IRecuperacionService, RecuperacionService>();
        servicios.TryAddSingleton(_ => ParametrosCorreos.Desde(configuracion));
        servicios.AddSingleton<IEnvioRecuperacion>(sp => new EnvioRecuperacionConsola(sp.GetRequiredService<IHostEnvironment>()));
        servicios.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(opciones =>
            {
                // Se lee al construir las opciones (primer uso), no al registrar: construir DI no exige configuración.
                var jwt = ConfiguracionJwt.Leer(configuracion);
                opciones.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true, ValidIssuer = jwt.Emisor,
                    ValidateAudience = true, ValidAudience = jwt.Audiencia,
                    ValidateIssuerSigningKey = true, IssuerSigningKey = jwt.Clave,
                    ValidateLifetime = true,
                    // Solo HS256 con la clave local; rechaza `alg: none` y otros algoritmos.
                    ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 }
                };
                opciones.Events = new JwtBearerEvents
                {
                    OnTokenValidated = ValidarVersionAsync,
                    // Mismo 401 que antes para ausente, inválido o vencido, sin revelar el motivo.
                    OnChallenge = contexto =>
                    {
                        contexto.HandleResponse();
                        contexto.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        contexto.Response.Headers.WWWAuthenticate = "Bearer";
                        return Task.CompletedTask;
                    }
                };
            });
        servicios.AddAuthorization();
        return servicios;
    }

    // FIN-044: un token firmado solo vale si su versión de credencial coincide con la de la base. Un fallo al consultarla
    // se propaga como error (500 sanitizado); nunca autentica.
    private static async Task ValidarVersionAsync(TokenValidatedContext contexto)
    {
        var sujeto = contexto.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var claims = contexto.Principal?.FindAll(EmisorJwt.ClaimVersion).ToArray() ?? [];
        var version = 0;
        if (sujeto == null || claims.Length > 1 || claims.Length == 1 &&
            !int.TryParse(claims[0].Value, NumberStyles.None, CultureInfo.InvariantCulture, out version))
        {
            contexto.Fail("Token sin identidad o versión de credencial válida.");
            return;
        }
        var actual = await contexto.HttpContext.RequestServices.GetRequiredService<IVersionesCredencialRepository>()
            .ConsultarAsync(sujeto, contexto.HttpContext.RequestAborted);
        if (actual != version) contexto.Fail("La versión de credencial del token ya no es la vigente.");
    }
}
