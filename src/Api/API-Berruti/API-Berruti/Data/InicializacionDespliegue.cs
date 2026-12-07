using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Data;

public enum EstadoSiembra { Vacia, Sembrada, Parcial }

// FIN-024 S8: Railway lo ejecuta antes de cada deploy. Aplica las migraciones pendientes y siembra la demo solo si la base
// no tiene usuarios. Nunca borra tablas ni datos: recrear la base desplegada es un paso manual de la guía.
public static class InicializacionDespliegue
{
    public const string Argumento = "--inicializar-despliegue";

    // Migrar y sembrar una base remota tarda más que el límite de comando de la aplicación (30 s en Production).
    private const int TiempoComandoSegundos = 300;

    // La siembra guarda primero sus contadores y después los usuarios: sus contadores sin usuarios es una siembra cortada.
    // Contadores que crea la siembra (ReinicioLocal.SembrarAsync). Las migraciones insertan otros (IC-, PG-, CO-, CS-, TI-):
    // contarlos haría que una base recién migrada pareciera a medio sembrar.
    public static readonly string[] PrefijosSiembra = ["US-", "RO-", "SA-"];

    public static EstadoSiembra Evaluar(int usuarios, int contadores) =>
        usuarios > 0 ? EstadoSiembra.Sembrada : contadores > 0 ? EstadoSiembra.Parcial : EstadoSiembra.Vacia;

    // En la capa gratuita de Railway MySQL se duerme y tarda unos segundos en despertar: el primer intento se rechaza.
    public static async Task<bool> EsperarBaseAsync(Func<Task<bool>> puedeConectar, int intentos, TimeSpan espera,
        Func<TimeSpan, Task> demorar)
    {
        for (var intento = 1; intento <= intentos; intento++)
        {
            if (await puedeConectar()) return true;
            if (intento < intentos) await demorar(espera);
        }
        return false;
    }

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
        if (!await EsperarBaseAsync(() => contexto.Database.CanConnectAsync(), 24, TimeSpan.FromSeconds(5), espera => Task.Delay(espera)))
        {
            Console.Error.WriteLine("Inicialización del despliegue: la base no respondió en 2 minutos.");
            return 1;
        }
        await contexto.Database.MigrateAsync();
        Console.WriteLine("Inicialización del despliegue: migraciones aplicadas.");

        var usuarios = await contexto.Usuarios.CountAsync();
        var estado = Evaluar(usuarios, await contexto.Contadores.CountAsync(c => PrefijosSiembra.Contains(c.Prefijo)));
        if (estado == EstadoSiembra.Sembrada)
        {
            Console.WriteLine($"Inicialización del despliegue: la base ya tiene {usuarios} usuario(s); no se siembra.");
            return 0;
        }
        if (estado == EstadoSiembra.Parcial)
        {
            Console.Error.WriteLine("Inicialización del despliegue: la base quedó a medio sembrar. Recreá la base (docs/how-to/deploy-railway.md) y volvé a desplegar.");
            return 1;
        }
        Console.WriteLine("Inicialización del despliegue: base vacía; se siembra la demo.");
        int resultado;
        try { resultado = await ReinicioLocal.SembrarAsync(servicios, alcance, contexto, contrasena); }
        catch (Exception)
        {
            resultado = 1;
        }
        // La siembra no es una sola transacción: si falla, la base puede quedar incompleta y no se repara sola.
        if (resultado != 0)
            Console.Error.WriteLine("Inicialización del despliegue: la siembra falló y la base puede quedar incompleta. Recreá la base (docs/how-to/deploy-railway.md) y volvé a desplegar.");
        return resultado;
    }
}
