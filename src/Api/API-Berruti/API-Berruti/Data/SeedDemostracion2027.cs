using API_Berruti.Data.Catalogo;
using API_Berruti.DTOs.Catalogo;
using API_Berruti.Services.Catalogo;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Data;

// Explicit, additive demo command. Calendar persistence and service generation are separate transactions.
public static class SeedDemostracion2027
{
    public const string Argumento = "--sembrar-demo-2027";
    public const string ArgumentoProduccion = "--sembrar-demo-2027-confirmado";

    public static bool SeSolicito(string[] args) => args.Any(argumento =>
        argumento.StartsWith("--sembrar-demo", StringComparison.Ordinal));

    public static bool ArgumentosValidos(string[] args, IHostEnvironment entorno) =>
        args.Length == 1 && string.Equals(args[0], entorno.IsProduction() ? ArgumentoProduccion : Argumento,
            StringComparison.Ordinal);

    public static async Task<int> EjecutarAsync(IServiceProvider servicios, IHostEnvironment entorno, string[] args)
    {
        if (!ArgumentosValidos(args, entorno))
        {
            Console.Error.WriteLine("Demo 2027: argumento inválido para el entorno actual.");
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
            try { await contexto.SaveChangesAsync(); }
            catch (Exception)
            {
                Console.Error.WriteLine("Demo 2027: falló la persistencia del calendario; la base puede requerir reintento después de verificar su estado.");
                return 1;
            }
        }

        try
        {
            var resultado = await alcance.ServiceProvider.GetRequiredService<IGeneracionServiciosService>()
                .GenerarAsync(new GenerarServiciosDto { Desde = plan.Desde, Hasta = plan.Hasta });
            Console.WriteLine($"Demo 2027: {resultado.Desde:yyyy-MM-dd}–{resultado.Hasta:yyyy-MM-dd}; " +
                $"servicios nuevos {resultado.ServiciosCreados}, existentes {resultado.ServiciosExistentes}; " +
                $"salidas nuevas {resultado.SalidasCreadas}, existentes {resultado.SalidasExistentes}.");
            return 0;
        }
        catch (Exception)
        {
            Console.Error.WriteLine("Demo 2027: calendario listo, pero falló la generación. El comando es repetible; no se afirma atomicidad entre ambas operaciones.");
            return 1;
        }
    }
}
