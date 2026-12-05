using API_Berruti.Data.Catalogo;
using API_Berruti.DTOs.Authentication;
using API_Berruti.Models.Authentication;
using API_Berruti.Models.Location;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Services.Location;
using API_Berruti.Services.Operational;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Data;

// Recrea la base local descartable: borra sus tablas, aplica las migraciones y siembra
// cuentas ficticias. La conexión ya pasó por ValidarConexion (solo localhost y bases locales).
public static class ReinicioLocal
{
    public const string Argumento = "--reset-local";

    private static readonly (string Nombre, string Correo, RolIngreso Rol)[] CuentasDemo =
    {
        ("Pasajero Demo", "pasajero.demo@example.test", RolIngreso.Pasajero),
        ("Cobrador Demo", "cobrador.demo@example.test", RolIngreso.Cobrador),
        ("Administrador Demo", "admin.demo@example.test", RolIngreso.Administrador),
    };

    public static async Task<int> EjecutarAsync(IServiceProvider servicios, IConfiguration configuracion, IHostEnvironment entorno)
    {
        var sembrar = entorno.IsDevelopment();
        var contrasena = configuracion["DemoSeed:Contrasena"];
        if (sembrar && (string.IsNullOrWhiteSpace(contrasena) || contrasena.Length > 255))
        {
            Console.Error.WriteLine("Reinicio local: falta la contraseña demo DemoSeed__Contrasena (1 a 255 caracteres).");
            return 2;
        }

        using var alcance = servicios.CreateScope();
        var contexto = alcance.ServiceProvider.GetRequiredService<BerrutiDbContext>();

        await BorrarTablasAsync(contexto);
        await contexto.Database.MigrateAsync();
        Console.WriteLine("Reinicio local: esquema recreado con las migraciones.");

        if (!sembrar) return 0;

        // Los servicios demo van desde mañana (respecto del día del reinicio) hasta el 31/12/2026, un día por salida SA-n
        // (MVP-006 L22); las tarifas cubren desde mañana por un año. El contador SA- queda en la última salida sembrada.
        var fecha = DateTime.Today.AddDays(1);
        var escenario = EscenarioOperativoDemo.ConstruirRango(fecha, EscenarioOperativoDemo.UltimoDiaDemo);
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
            var usuario = await cuentas.CrearUsuarioAsync(nombre, correo, contrasena!, rol.Identificador);
            if (rolIngreso == RolIngreso.Cobrador) cobradores.Add(usuario.Identificador);
            if (rolIngreso == RolIngreso.Pasajero) pasajeroDemoId = usuario.Identificador;
            Console.WriteLine($"Reinicio local: cuenta {correo} ({rolIngreso}).");
        }

        contexto.Paradas.AddRange(escenario.Paradas);
        contexto.Tramos.AddRange(escenario.Tramos);
        contexto.Salidas.AddRange(escenario.Salidas);
        contexto.ParadasSalida.AddRange(escenario.ParadasSalida);
        contexto.AsientosSalida.AddRange(escenario.AsientosSalida);
        contexto.Servicios.AddRange(escenario.Servicios);
        contexto.Tarifas.AddRange(escenario.Tarifas);
        // MVP-009: el cobrador demo viaja en ambos servicios y publica su ubicación desde el celular.
        contexto.AsignacionesCobrador.AddRange(cobradores.SelectMany(usuarioId =>
            escenario.Servicios.Select(s => new AsignacionCobrador { UsuarioId = usuarioId, ServicioId = s.Id })));
        await contexto.SaveChangesAsync();
        // MVP-006: el pasajero demo tiene un conjunto de 20 unidades por tramo (Ombúes → Colonia, un transbordo) en el mes en curso de Uruguay.
        var (conjuntoDemo, abonosDemo) = FabricaAbonos.Construir(pasajeroDemoId!,
            escenario.Tramos.Select(t => (t.OrigenId, t.DestinoId)).ToList(),
            FabricaAbonos.PrimerDiaDelMes(DateTime.UtcNow, alcance.ServiceProvider.GetRequiredService<ParametrosUbicacion>().ZonaHoraria), 20, 1, DateTime.UtcNow);
        contexto.AsignacionesAbonos.Add(conjuntoDemo);
        contexto.Abonos.AddRange(abonosDemo);
        await contexto.SaveChangesAsync();
        Console.WriteLine($"Reinicio local: abonos demo del pasajero ({abonosDemo.Count} abonos de 20 unidades, mes {conjuntoDemo.VigenteDesde:yyyy-MM}).");
        Console.WriteLine($"Reinicio local: escenario operativo {fecha:yyyy-MM-dd} a {EscenarioOperativoDemo.UltimoDiaDemo:yyyy-MM-dd} ({escenario.Paradas.Count} paradas, {escenario.Tramos.Count} tramos, {escenario.Salidas.Count} salidas, {escenario.AsientosSalida.Count} asientos de salida, {escenario.Servicios.Count} servicios, {escenario.Tarifas.Count} tarifas, {cobradores.Count * escenario.Servicios.Count} asignaciones de cobrador).");
        // FIN-001: catálogo transcripto del horario publicado. Reutiliza las paradas del escenario por nombre.
        var catalogo = HorariosPublicados.Construir(HorariosPublicados.LeerRecurso(), escenario.Paradas);
        contexto.Paradas.AddRange(catalogo.ParadasNuevas);
        contexto.BloquesHorario.AddRange(catalogo.Bloques);
        contexto.Rutas.AddRange(catalogo.Rutas);
        contexto.ParadasRuta.AddRange(catalogo.ParadasRuta);
        contexto.SalidasCatalogo.AddRange(catalogo.Salidas);
        contexto.HorasSalida.AddRange(catalogo.Horas);
        contexto.Feriados.AddRange(catalogo.Feriados);
        contexto.ExcepcionesCalendario.AddRange(catalogo.Excepciones);
        await contexto.SaveChangesAsync();
        Console.WriteLine($"Reinicio local: catálogo de horarios ({catalogo.Bloques.Count} bloques, {catalogo.Rutas.Count} rutas, {catalogo.Salidas.Count} salidas, {catalogo.Feriados.Count} feriados, {catalogo.Excepciones.Count} excepciones).");
        return 0;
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
