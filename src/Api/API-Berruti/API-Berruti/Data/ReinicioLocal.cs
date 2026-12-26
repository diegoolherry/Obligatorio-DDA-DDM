using System.Globalization;
using API_Berruti.Data.Catalogo;
using API_Berruti.DTOs.Authentication;
using API_Berruti.DTOs.Catalogo;
using API_Berruti.Models.Authentication;
using API_Berruti.Models.Catalogo;
using API_Berruti.Models.Location;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Repositories.Catalogo;
using API_Berruti.Services.Catalogo;
using API_Berruti.Services.Location;
using API_Berruti.Services.Operational;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Data;

// Recrea la base local descartable: borra sus tablas, aplica las migraciones y siembra cuentas ficticias,
// el flujo demo y todo el catálogo desde hoy hasta el 31/12 (FIN-017). La conexión ya pasó por
// ValidarConexion (solo localhost y bases locales).
public static class ReinicioLocal
{
    public const string Argumento = "--reset-local";

    // El tiempo de espera de comando de la aplicación es de 5 s (ConfiguracionAutenticacion). El reinicio borra todas las tablas
    // de una vez y guarda miles de asientos por lote: solo sus propios DbContext usan este límite mayor; la aplicación no cambia.
    private const int TiempoComandoSegundos = 120;

    private static readonly (string Nombre, string Correo, RolIngreso Rol)[] CuentasDemo =
    {
        ("Pasajero Demo", "pasajero.demo@example.test", RolIngreso.Pasajero),
        ("Cobrador Demo", "cobrador.demo@example.test", RolIngreso.Cobrador),
        ("Administrador Demo", "admin.demo@example.test", RolIngreso.Administrador),
    };

    public static async Task<int> EjecutarAsync(IServiceProvider servicios, IConfiguration configuracion, IHostEnvironment entorno)
    {
        // FIN-024: Production acepta una base remota real; el reinicio borra todas las tablas y nunca se ejecuta ahí.
        if (entorno.IsProduction())
        {
            Console.Error.WriteLine("Reinicio local: no se ejecuta en Production; el despliegue usa --inicializar-despliegue.");
            return 2;
        }
        var sembrar = entorno.IsDevelopment();
        var contrasena = configuracion["DemoSeed:Contrasena"];
        if (sembrar && (string.IsNullOrWhiteSpace(contrasena) || contrasena.Length > 255))
        {
            Console.Error.WriteLine("Reinicio local: falta la contraseña demo DemoSeed__Contrasena (1 a 255 caracteres).");
            return 2;
        }

        using var alcance = servicios.CreateScope();
        var contexto = alcance.ServiceProvider.GetRequiredService<BerrutiDbContext>();

        contexto.Database.SetCommandTimeout(TiempoComandoSegundos);

        await BorrarTablasAsync(contexto);
        await contexto.Database.MigrateAsync();
        Console.WriteLine("Reinicio local: esquema recreado con las migraciones.");

        if (!sembrar) return 0;
        return await SembrarAsync(servicios, alcance, contexto, contrasena!);
    }

    // Siembra la demo sobre una base recién migrada y vacía. La usan el reinicio local y la inicialización del despliegue (FIN-024).
    internal static async Task<int> SembrarAsync(IServiceProvider servicios, IServiceScope alcance, BerrutiDbContext contexto,
        string contrasena)
    {
        // FIN-017 S8: el reinicio cubre desde hoy (fecha local de Uruguay) hasta el último día con calendario cargado.
        var catalogoArchivo = HorariosPublicados.LeerRecurso();
        var hoy = PlanReinicioLocal.Hoy(TimeProvider.System.GetUtcNow(), servicios.GetRequiredService<ParametrosUbicacion>().ZonaHoraria);
        var ultimoDia = PlanReinicioLocal.UltimoDia((catalogoArchivo.Feriados ?? [])
            .Select(f => new Feriado { Fecha = DateTime.ParseExact(f.Fecha, "yyyy-MM-dd", CultureInfo.InvariantCulture) }));
        var plan = PlanReinicioLocal.Crear(hoy, ultimoDia);
        if (plan.SinTrabajo)
            Console.WriteLine($"Reinicio local: el día {hoy:yyyy-MM-dd} es posterior al último día con calendario cargado ({ultimoDia:yyyy-MM-dd}): no se generan servicios ni escenario demo.");

        // El flujo demo (Ombúes → Radial → Colonia) se repite todos los días del plan: salidas SA-1 ... SA-n y el contador SA- queda en n.
        var inicio = hoy.ToDateTime(TimeOnly.MinValue);
        var escenario = EscenarioOperativoDemo.ConstruirRango(inicio, plan.SinTrabajo ? inicio.AddDays(-1) : ultimoDia.ToDateTime(TimeOnly.MinValue));
        contexto.Contadores.AddRange(new ContadorEntidad { Prefijo = "US-" }, new ContadorEntidad { Prefijo = "RO-" },
            new ContadorEntidad { Prefijo = "SA-", Ultimo = escenario.Salidas.Count });
        await contexto.SaveChangesAsync();
        contexto.ChangeTracker.Clear();

        var cuentas = alcance.ServiceProvider.GetRequiredService<ICuentasRepository>();
        var cobradores = new List<string>();
        string? pasajeroDemoId = null;
        foreach (var (nombre, correo, rolIngreso) in CuentasDemo)
        {
            var rol = await cuentas.CrearRolAsync(rolIngreso);
            var usuario = await cuentas.CrearUsuarioAsync(nombre, correo, contrasena, rol.Identificador);
            if (rolIngreso == RolIngreso.Cobrador) cobradores.Add(usuario.Identificador);
            if (rolIngreso == RolIngreso.Pasajero) pasajeroDemoId = usuario.Identificador;
            Console.WriteLine($"Reinicio local: cuenta {correo} ({rolIngreso}).");
        }
        // FIN-045-01: el rol queda disponible para asignarlo; la demo no trae cuenta vendedora ni agencias.
        // En una base ya sembrada lo agrega la migración VendedoresAgencias.
        await cuentas.CrearRolAsync(RolIngreso.Vendedor);

        // Paradas, tramos y tarifas demo primero: las tarifas cubren hasta el último día, así el catálogo las conserva y no
        // estima esos dos tramos. Después salidas, asientos y servicios por lotes de días, cada lote con su propio SaveChanges.
        contexto.Paradas.AddRange(escenario.Paradas);
        contexto.Tramos.AddRange(escenario.Tramos);
        contexto.Tarifas.AddRange(escenario.Tarifas);
        await contexto.SaveChangesAsync();
        // MVP-006: el pasajero demo tiene un conjunto de 20 unidades por tramo (Ombúes → Colonia, un transbordo) en el mes en curso de Uruguay.
        var (conjuntoDemo, abonosDemo) = FabricaAbonos.Construir(pasajeroDemoId!,
            escenario.Tramos.Select(t => (t.OrigenId, t.DestinoId)).ToList(),
            FabricaAbonos.PrimerDiaDelMes(DateTime.UtcNow, alcance.ServiceProvider.GetRequiredService<ParametrosUbicacion>().ZonaHoraria), 20, 1, DateTime.UtcNow);
        contexto.AsignacionesAbonos.Add(conjuntoDemo);
        contexto.Abonos.AddRange(abonosDemo);
        await contexto.SaveChangesAsync();
        Console.WriteLine($"Reinicio local: abonos demo del pasajero ({abonosDemo.Count} abonos de 20 unidades, mes {conjuntoDemo.VigenteDesde:yyyy-MM}).");
        contexto.ChangeTracker.Clear();
        foreach (var (desde, hasta) in plan.Lotes)
        {
            var salidas = escenario.Salidas.Where(s => s.Fecha >= desde && s.Fecha <= hasta).ToList();
            var ids = salidas.Select(s => s.Id).ToHashSet();
            contexto.Salidas.AddRange(salidas);
            contexto.ParadasSalida.AddRange(escenario.ParadasSalida.Where(p => ids.Contains(p.SalidaId)));
            contexto.AsientosSalida.AddRange(escenario.AsientosSalida.Where(a => ids.Contains(a.SalidaId)));
            contexto.Servicios.AddRange(escenario.Servicios.Where(sv => DateOnly.FromDateTime(sv.Salida) >= desde && DateOnly.FromDateTime(sv.Salida) <= hasta));
            await contexto.SaveChangesAsync();
            contexto.ChangeTracker.Clear();
        }
        Console.WriteLine($"Reinicio local: escenario operativo demo {hoy:yyyy-MM-dd} a {ultimoDia:yyyy-MM-dd} ({plan.Dias} días, {escenario.Paradas.Count} paradas, {escenario.Tramos.Count} tramos, {escenario.Salidas.Count} salidas, {escenario.AsientosSalida.Count} asientos de salida, {escenario.Servicios.Count} servicios, {escenario.Tarifas.Count} tarifas).");

        // FIN-001: catálogo transcripto del horario publicado. Reutiliza las paradas del escenario por nombre.
        var catalogo = HorariosPublicados.Construir(catalogoArchivo, escenario.Paradas);
        contexto.Paradas.AddRange(catalogo.ParadasNuevas);
        contexto.BloquesHorario.AddRange(catalogo.Bloques);
        contexto.Rutas.AddRange(catalogo.Rutas);
        contexto.ParadasRuta.AddRange(catalogo.ParadasRuta);
        contexto.SalidasCatalogo.AddRange(catalogo.Salidas);
        contexto.HorasSalida.AddRange(catalogo.Horas);
        contexto.Feriados.AddRange(catalogo.Feriados);
        contexto.ExcepcionesCalendario.AddRange(catalogo.Excepciones);
        await contexto.SaveChangesAsync();
        contexto.ChangeTracker.Clear();
        Console.WriteLine($"Reinicio local: catálogo de horarios ({catalogo.Bloques.Count} bloques, {catalogo.Rutas.Count} rutas, {catalogo.Salidas.Count} salidas, {catalogo.Horas.Count(h => h.Estimada)} horas estimadas, {catalogo.Feriados.Count} feriados, {catalogo.Excepciones.Count} excepciones).");
        if (catalogo.RutasSinReferencia.Count > 0)
            Console.WriteLine($"Reinicio local: rutas sin horas completas: {string.Join(", ", catalogo.RutasSinReferencia)}.");

        // FIN-017 S8: genera todo el catálogo del plan en lotes. Cada lote es una solicitud de generación (y una transacción)
        // independiente con su propio alcance de DbContext; repetirla no duplica nada.
        var totales = new ResultadoReinicio();
        try
        {
            foreach (var (desde, hasta) in plan.Lotes)
            {
                using var alcanceLote = servicios.CreateScope();
                alcanceLote.ServiceProvider.GetRequiredService<BerrutiDbContext>().Database.SetCommandTimeout(TiempoComandoSegundos);
                var generador = alcanceLote.ServiceProvider.GetRequiredService<IGeneracionServiciosService>();
                // El reinicio local es un seed, no una acción administrativa: sin actor no se escribe auditoría.
                var resultado = await generador.GenerarAsync(new GenerarServiciosDto { Desde = desde, Hasta = hasta });
                totales.Sumar(resultado);
                Console.WriteLine($"Reinicio local: catálogo {desde:yyyy-MM-dd} a {hasta:yyyy-MM-dd}: {resultado.SalidasCreadas} salidas, {resultado.ServiciosCreados} servicios, {resultado.TarifasCreadas} tarifas.");
            }
        }
        catch (Exception e) when (e is ArgumentException or GeneracionNoPosibleException or GeneracionConcurrenteException or ContadorSalidasException)
        {
            Console.Error.WriteLine($"Reinicio local: falló la generación del catálogo: {e.Message}");
            return 1;
        }
        Console.WriteLine($"Reinicio local: catálogo generado ({plan.Dias} días, {totales.Salidas} salidas, {totales.Servicios} servicios, {totales.Tarifas} tarifas estimadas, {totales.Tramos} tramos nuevos).");

        // MVP-009 / FIN-017 S9: el cobrador demo ve todos los servicios (demo y catálogo) y elige en cuál compartir su ubicación.
        // La regla de autorización no cambia: solo un servicio asignado puede publicar. Inserción masiva por lotes.
        var servicioIds = await contexto.Servicios.AsNoTracking().Select(s => s.Id).ToListAsync();
        var asignaciones = PlanReinicioLocal.Asignaciones(cobradores, servicioIds);
        foreach (var lote in PlanReinicioLocal.Particionar(asignaciones, PlanReinicioLocal.AsignacionesPorLote))
        {
            contexto.AsignacionesCobrador.AddRange(lote);
            await contexto.SaveChangesAsync();
            contexto.ChangeTracker.Clear();
        }
        Console.WriteLine($"Reinicio local: {asignaciones.Count} asignaciones de cobrador ({cobradores.Count} cobrador(es) en {servicioIds.Count} servicios).");
        return 0;
    }

    // Suma de los resultados de los lotes de generación del catálogo.
    private sealed class ResultadoReinicio
    {
        public int Salidas { get; private set; }
        public int Servicios { get; private set; }
        public int Tarifas { get; private set; }
        public int Tramos { get; private set; }

        public void Sumar(ResultadoGeneracionDto resultado)
        {
            Salidas += resultado.SalidasCreadas;
            Servicios += resultado.ServiciosCreados;
            Tarifas += resultado.TarifasCreadas;
            Tramos += resultado.TramosCreados;
        }
    }

    private static async Task BorrarTablasAsync(BerrutiDbContext contexto)
    {
        var tablas = await contexto.Database
            .SqlQueryRaw<string>("SELECT TABLE_NAME AS Value FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE()")
            .ToListAsync();
        if (tablas.Count == 0) return;

        var conexion = contexto.Database.GetDbConnection();
        await conexion.OpenAsync();
        try
        {
            await using var comando = conexion.CreateCommand();
            // Los nombres vienen de information_schema de la base local validada, no del usuario.
            var borrar = string.Join(", ", tablas.Select(t => $"`{t.Replace("`", "``")}`"));
            // El comando manual no pasa por EF: no hereda SetCommandTimeout y toma el DefaultCommandTimeout de la conexión.
            comando.CommandTimeout = TiempoComandoSegundos;
            comando.CommandText = $"SET FOREIGN_KEY_CHECKS = 0; DROP TABLE {borrar}; SET FOREIGN_KEY_CHECKS = 1;";
            await comando.ExecuteNonQueryAsync();
        }
        finally
        {
            await conexion.CloseAsync();
        }
        Console.WriteLine($"Reinicio local: {tablas.Count} tablas borradas.");
    }
}
