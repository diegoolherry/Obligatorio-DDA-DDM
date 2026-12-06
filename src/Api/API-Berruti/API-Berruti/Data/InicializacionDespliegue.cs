using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Data;

// FIN-024 S8: Railway lo ejecuta antes de cada deploy. Aplica las migraciones pendientes y siembra la demo solo si la base
// no tiene usuarios. Nunca borra tablas ni datos: recrear la base desplegada es un paso manual de la guía.
public static class InicializacionDespliegue
{
    public const string Argumento = "--inicializar-despliegue";

    // Migrar y sembrar una base remota tarda más que el límite de comando de la aplicación (30 s en Production).
    private const int TiempoComandoSegundos = 300;

    public static bool DebeSembrar(int usuariosExistentes) => usuariosExistentes == 0;

    public static async Task<int> EjecutarAsync(IServiceProvider servicios, IConfiguration configuracion, IHostEnvironment entorno)
    {
        if (!entorno.IsProduction())
        {
            Console.Error.WriteLine("Inicialización del despliegue: solo se ejecuta en Production; en local usá --reset-local.");
            return 2;
        }
        var contrasena = configuracion["DemoSeed:Contrasena"];
        if (string.IsNullOrWhiteSpace(contrasena) || contrasena.Length > 255)
        {
            Console.Error.WriteLine("Inicialización del despliegue: falta la contraseña demo DemoSeed__Contrasena (1 a 255 caracteres).");
            return 2;
        }

        using var alcance = servicios.CreateScope();
        BerrutiDbContext contexto;
        try { contexto = alcance.ServiceProvider.GetRequiredService<BerrutiDbContext>(); }
        catch (InvalidOperationException)
        {
            // ValidarConexion rechaza la cadena; no se muestra porque contiene la contraseña.
            Console.Error.WriteLine("Inicialización del despliegue: ConnectionStrings__Berruti falta o es inválida (usuario root, sin usuario o sin contraseña).");
            return 2;
        }
        contexto.Database.SetCommandTimeout(TiempoComandoSegundos);
        await contexto.Database.MigrateAsync();
        Console.WriteLine("Inicialización del despliegue: migraciones aplicadas.");

        var usuarios = await contexto.Usuarios.CountAsync();
        if (!DebeSembrar(usuarios))
        {
            Console.WriteLine($"Inicialización del despliegue: la base ya tiene {usuarios} usuario(s); no se siembra.");
            return 0;
        }
        Console.WriteLine("Inicialización del despliegue: base vacía; se siembra la demo.");
        return await ReinicioLocal.SembrarAsync(servicios, alcance, contexto, contrasena);
    }
}
