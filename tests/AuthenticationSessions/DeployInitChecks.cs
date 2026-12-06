using API_Berruti.Data;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

// FIN-024 S8: the deploy initialization migrates and seeds only an empty database, never drops tables, and runs only in
// Production. Without a database: the refusals happen before any service is resolved (the provider has no DbContext).
internal static class DeployInitChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        using var sinBase = new ServiceCollection().BuildServiceProvider();

        check(await InicializacionDespliegue.EjecutarAsync(sinBase, Config("demo-ficticia"), new Entorno("Development")) == 2,
            "deploy init refuses Development without touching the database");
        check(await InicializacionDespliegue.EjecutarAsync(sinBase, Config("demo-ficticia"), new Entorno("PurchaseTests")) == 2,
            "deploy init refuses test environments without touching the database");
        check(await InicializacionDespliegue.EjecutarAsync(sinBase, Config(null), new Entorno("Production")) == 2,
            "deploy init requires DemoSeed:Contrasena before touching the database");
        check(await InicializacionDespliegue.EjecutarAsync(sinBase, Config(new string('x', 256)), new Entorno("Production")) == 2,
            "deploy init rejects a demo password longer than 255 characters");

        check(InicializacionDespliegue.Evaluar(usuarios: 0, contadores: 0) == EstadoSiembra.Vacia
            && InicializacionDespliegue.Evaluar(usuarios: 3, contadores: 3) == EstadoSiembra.Sembrada
            && InicializacionDespliegue.Evaluar(usuarios: 1, contadores: 0) == EstadoSiembra.Sembrada,
            "deploy init seeds only an empty database and skips a seeded one");
        check(InicializacionDespliegue.Evaluar(usuarios: 0, contadores: 3) == EstadoSiembra.Parcial,
            "deploy init detects a half-seeded database (counters without users) instead of seeding again");

        // Verifier finding 1: the destructive local reset must never run against the deployed database.
        foreach (var nombre in new[] { "Production", "production" })
            check(await ReinicioLocal.EjecutarAsync(sinBase, Config("demo-ficticia"), new Entorno(nombre)) == 2,
                $"local reset refuses {nombre} without touching the database");

        var fuente = File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(), "src/Api/API-Berruti/API-Berruti/Data/InicializacionDespliegue.cs"));
        check(!fuente.Contains("DROP", StringComparison.OrdinalIgnoreCase) && !fuente.Contains("BorrarTablas")
            && !fuente.Contains("EnsureDeleted"), "deploy init never drops tables or the database");
    }

    private static IConfiguration Config(string? contrasena) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["DemoSeed:Contrasena"] = contrasena }).Build();

    private sealed class Entorno(string nombre) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = nombre;
        public string ApplicationName { get; set; } = "DeployInitChecks";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
