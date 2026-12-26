using API_Berruti.Data.Catalogo;
using API_Berruti.DTOs.Catalogo;
using API_Berruti.Repositories.Catalogo;
using API_Berruti.Services.Catalogo;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Data;

// Explicit, additive demo command. Calendar persistence and each service generation batch are separate transactions.
public static class SeedDemostracion2027
{
    public const string Argumento = PlanDemostracion2027.Argumento;
    public const string ArgumentoProduccion = PlanDemostracion2027.ArgumentoProduccion;
    // Same command timeout as the local reset uses for its own generation batches; the running API keeps its default.
    private const int TiempoComandoSegundos = 120;

    public static bool SeSolicito(string[] args) => args.Any(argumento =>
        argumento.StartsWith("--sembrar-demo", StringComparison.Ordinal));

    public static bool ArgumentosValidos(string[] args, IHostEnvironment entorno) =>
        PlanDemostracion2027.TryLeerArgumentos(args, entorno.IsProduction(), out _);

    public static async Task<int> EjecutarAsync(IServiceProvider servicios, IHostEnvironment entorno, string[] args)
    {
        if (!PlanDemostracion2027.TryLeerArgumentos(args, entorno.IsProduction(), out var rango))
        {
            Console.Error.WriteLine("Demo 2027: argumento inválido para el entorno actual. " +
                "Formato: <argumento de siembra> [--hasta=yyyy-MM] (mes de 2027).");
            return 2;
        }

        using var alcance = servicios.CreateScope();
        var contexto = alcance.ServiceProvider.GetRequiredService<BerrutiDbContext>();
        PlanCalendarioDemostracion2027 plan;
        var bloques = await contexto.BloquesHorario.ToListAsync();
        var feriados = await contexto.Feriados.ToListAsync();
        var excepciones = await contexto.ExcepcionesCalendario.ToListAsync();
        try
        {
            plan = PlanDemostracion2027.Crear(HorariosPublicados.LeerRecurso(), bloques, feriados, excepciones);
        }
        catch (InvalidOperationException error)
        {
            Console.Error.WriteLine("Demo 2027: preflight rechazado; no se guardaron cambios. " + error.Message);
            return 2;
        }

        // Solo luego de validar todos los bloques y las filas del calendario se modifica el catálogo persistido.
        foreach (var bloque in plan.BloquesAExtender) bloque.VigenteHasta = plan.Hasta.ToDateTime(TimeOnly.MinValue);
        contexto.Feriados.AddRange(plan.FeriadosAAgregar);
        contexto.ExcepcionesCalendario.AddRange(plan.ExcepcionesAAgregar);
        if (contexto.ChangeTracker.HasChanges())
        {
            try
            {
                // Transacción explícita: este guardado empieza por un UPDATE y el proveedor no abre la suya a tiempo.
                await using var transaccion = await contexto.Database.BeginTransactionAsync();
                await contexto.SaveChangesAsync();
                await transaccion.CommitAsync();
            }
            catch (Exception)
            {
                Console.Error.WriteLine("Demo 2027: falló la persistencia del calendario; la base puede requerir reintento después de verificar su estado.");
                return 1;
            }
        }

        try
        {
            var resultado = await PlanDemostracion2027.GenerarPorLotesAsync(plan, async solicitud =>
            {
                // Each batch gets its own scope and DbContext so a batch never carries the previous batches' tracked rows.
                using var alcanceLote = servicios.CreateScope();
                alcanceLote.ServiceProvider.GetRequiredService<BerrutiDbContext>().Database.SetCommandTimeout(TiempoComandoSegundos);
                return await alcanceLote.ServiceProvider.GetRequiredService<IGeneracionServiciosService>().GenerarAsync(solicitud);
            }, (desde, hasta, lote) => Console.WriteLine(
                $"Demo 2027: lote {desde:yyyy-MM-dd} a {hasta:yyyy-MM-dd}: servicios nuevos {lote.ServiciosCreados}, salidas nuevas {lote.SalidasCreadas}."), rango.Hasta);
            Console.WriteLine($"Demo 2027: {rango.Desde:yyyy-MM-dd}–{rango.Hasta:yyyy-MM-dd} en {resultado.Lotes} lotes; " +
                $"servicios nuevos {resultado.ServiciosCreados}, existentes {resultado.ServiciosExistentes}; " +
                $"salidas nuevas {resultado.SalidasCreadas}, existentes {resultado.SalidasExistentes}.");
            return 0;
        }
        catch (Exception error)
        {
            // Domain messages are safe to show (same set ReinicioLocal reports); provider/driver messages may expose server details.
            var detalle = error is ArgumentException or GeneracionNoPosibleException or GeneracionConcurrenteException or ContadorSalidasException
                ? $"{error.GetType().Name}: {error.Message}" : error.GetType().Name;
            Console.Error.WriteLine($"Demo 2027: calendario listo, pero falló la generación ({detalle}). " +
                "Los lotes ya guardados se conservan; el comando es repetible y no duplica lo existente. No se afirma atomicidad entre lotes.");
            return 1;
        }
    }
}
