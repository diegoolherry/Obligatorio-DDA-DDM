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

        // First Railway deploy: migrations insert their own counters (IC-, PG-, CO-, CS-, TI-); only the seed's counters
        // may mark a half-seeded database, or a freshly migrated database is never seeded.
        var raiz = Directory.GetCurrentDirectory();
        var prefijosMigraciones = Directory.GetFiles(Path.Combine(raiz, "scripts/database"), "*.sql")
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), @"INSERT INTO `contador_entidad`[^;]*?VALUES \('([A-Z]+-)'")
                .Select(m => m.Groups[1].Value))
            .ToHashSet();
        var reinicio = File.ReadAllText(Path.Combine(raiz, "src/Api/API-Berruti/API-Berruti/Data/ReinicioLocal.cs"));
        check(prefijosMigraciones.SetEquals(["IC-", "PG-", "CO-", "CS-", "TI-"])
            && InicializacionDespliegue.PrefijosSiembra.Length > 0
            && InicializacionDespliegue.PrefijosSiembra.All(p => !prefijosMigraciones.Contains(p) && reinicio.Contains($"Prefijo = \"{p}\"")),
            "half-seed detection counts only the seed's own counters, never the ones migrations insert");

        // Railway Free plan: MySQL sleeps and needs a few seconds to wake; the first connection is refused.
        var intentos = 0;
        var esperas = new List<TimeSpan>();
        var despierta = await InicializacionDespliegue.EsperarBaseAsync(() => Task.FromResult(++intentos >= 3), 24, TimeSpan.FromSeconds(5),
            espera => { esperas.Add(espera); return Task.CompletedTask; });
        check(despierta && intentos == 3 && esperas.Count == 2 && esperas.All(e => e == TimeSpan.FromSeconds(5)),
            "deploy init waits for a sleeping database and stops waiting once it answers");
        intentos = 0;
        esperas.Clear();
        var nunca = await InicializacionDespliegue.EsperarBaseAsync(() => { intentos++; return Task.FromResult(false); }, 4, TimeSpan.FromSeconds(5),
            espera => { esperas.Add(espera); return Task.CompletedTask; });
        check(!nunca && intentos == 4 && esperas.Count == 3, "deploy init gives up after the configured attempts without a trailing wait");

        // Railway Free plan at runtime: the first request after idle waits for MySQL instead of failing (VigiliaBase).
        var reloj = new RelojManual(new DateTimeOffset(2026, 12, 7, 1, 0, 0, TimeSpan.Zero));
        var vigilia = new VigiliaBase(reloj);
        var sondeos = 0;
        var demoras = new List<TimeSpan>();
        Func<TimeSpan, Task> demorar = d => { demoras.Add(d); return Task.CompletedTask; };
        var lista = await vigilia.AsegurarAsync(() => Task.FromResult(++sondeos >= 3), demorar);
        check(lista && sondeos == 3 && demoras.Count == 2 && demoras.All(d => d == TimeSpan.FromSeconds(1)),
            "the first request waits for a sleeping database, probing every second until it answers");
        sondeos = 0;
        reloj.Avanzar(TimeSpan.FromSeconds(29));
        check(await vigilia.AsegurarAsync(() => Task.FromResult(++sondeos > 0), demorar) && sondeos == 0,
            "a database contacted less than 30 s ago is not probed again");
        vigilia.Registrar();
        reloj.Avanzar(TimeSpan.FromSeconds(29));
        check(await vigilia.AsegurarAsync(() => Task.FromResult(++sondeos > 0), demorar) && sondeos == 0,
            "a successful request refreshes the 30 s window");
        reloj.Avanzar(TimeSpan.FromSeconds(31));
        check(await vigilia.AsegurarAsync(() => Task.FromResult(++sondeos > 0), demorar) && sondeos == 1,
            "after 30 s idle the database is probed again");
        reloj.Avanzar(TimeSpan.FromMinutes(5));
        sondeos = 0;
        demoras.Clear();
        check(!await vigilia.AsegurarAsync(() => { sondeos++; return Task.FromResult(false); }, demorar) && sondeos == 8 && demoras.Count == 7,
            "the wait gives up after 8 probes (about 8 s) and lets the request fail normally");
        var programa = File.ReadAllText(Path.Combine(raiz, "src/Api/API-Berruti/API-Berruti/Program.cs"));
        check(programa.Contains("if (app.Environment.IsProduction()) app.UseMiddleware<EsperaBaseDormida>();")
            && programa.IndexOf("UseMiddleware<EsperaBaseDormida>", StringComparison.Ordinal) < programa.IndexOf("app.UseMiddleware<LimiteAutenticacion>", StringComparison.Ordinal),
            "the database wait runs only in Production and before authentication");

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

    private sealed class RelojManual(DateTimeOffset inicio) : TimeProvider
    {
        private DateTimeOffset _ahora = inicio;
        public void Avanzar(TimeSpan lapso) => _ahora += lapso;
        public override DateTimeOffset GetUtcNow() => _ahora;
    }

    private sealed class Entorno(string nombre) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = nombre;
        public string ApplicationName { get; set; } = "DeployInitChecks";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
