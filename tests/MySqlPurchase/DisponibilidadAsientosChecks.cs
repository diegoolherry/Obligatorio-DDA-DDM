using API_Berruti.Data;
using API_Berruti.DTOs.Authentication;
using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Authentication;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Repositories.Operational;
using API_Berruti.Services.Identifiers;
using API_Berruti.Services.Operational;
using API_Berruti.Services.Vehiculos;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

// FIN-003 T5 (S3, S6, S7): comprobaciones contra MySQL real de la elección de asiento por intervalo y de la clave de
// creación de intentos. Cada comprobación crea sus propias filas (paradas, tramos, salida con 3 ocurrencias de parada,
// servicios [1,2), [2,3) y [1,3), asientos de VE-46 y dos pasajeros) con sufijos únicos, que se conservan: no hay limpieza.
// Las carreras usan el camino de producción (IntentosCompraRepository.CrearAsync) con un DbContext propio por tarea,
// el interceptor de espera de bloqueo de la API y ambos órdenes de arranque, con un desfase de 0..16 ms entre las tareas.
static class DisponibilidadAsientosChecks
{
    private const int Iteraciones = 10;
    private const int IteracionesAdyacentes = 5;
    private const int Asiento = 7;

    public static async Task EjecutarAsync(string conexion, string contrasena)
    {
        var f = await DisponibilidadFixture.CrearAsync(conexion, contrasena);
        await SuperpuestosAsync(f, primeroEsA: true);
        await SuperpuestosAsync(f, primeroEsA: false);
        await AdyacentesAsync(f, primeroEsA: true);
        await AdyacentesAsync(f, primeroEsA: false);
        await FueraDelPlanoAsync(f);
        await ClaveConcurenteAsync(f, conAsiento: true, primeroEsA: true);
        await ClaveConcurenteAsync(f, conAsiento: true, primeroEsA: false);
        await ClaveConcurenteAsync(f, conAsiento: false, primeroEsA: true);
        await ClaveConcurenteAsync(f, conAsiento: false, primeroEsA: false);
        await ClaveConOtraSeleccionAsync(f);
        await PlanoDeAsientosAsync(f);
        await ServicioMalMapeadoAsync(f);
        await RangoDeParadasDelServicioAsync(f);
    }

    // ---------- 1. Mismo asiento, intervalos superpuestos (a < d && c < b): una sola ganadora ----------
    // Cada iteración usa una salida nueva y un par de servicios cuyos intervalos se superponen (incluido el mismo servicio).
    private static async Task SuperpuestosAsync(DisponibilidadFixture f, bool primeroEsA)
    {
        var orden = primeroEsA ? "passenger A first" : "passenger B first";
        for (var i = 0; i < Iteraciones; i++)
        {
            var e = await f.CrearSalidaAsync();
            var (servicioA, servicioB) = (i % 4) switch
            {
                0 => (e.S13, e.S12),
                1 => (e.S12, e.S13),
                2 => (e.S13, e.S23),
                _ => (e.S12, e.S12)
            };
            var antes = await f.LeerContadorAsync("IC-");
            var (a, b) = await f.CompetirAsync(i, primeroEsA,
                () => f.IntentarAsync(f.PasajeroA, [(servicioA, Asiento)], null),
                () => f.IntentarAsync(f.PasajeroB, [(servicioB, Asiento)], null));
            var etiqueta = $"overlap {orden} #{i + 1}";
            var ganadores = new[] { a, b }.Count(r => r.Error is null);
            var perdedor = new[] { a, b }.SingleOrDefault(r => r.Error is not null);
            Verificar(ganadores == 1, $"{etiqueta}: exactly one of the two passengers created an intent (observed {ganadores}; A: {a.Descripcion}, B: {b.Descripcion})");
            Verificar(perdedor?.Error is AsientoSolicitadoNoDisponibleException { Numero: Asiento },
                $"{etiqueta}: the other passenger got AsientoSolicitadoNoDisponibleException for seat {Asiento} (observed {perdedor?.Descripcion})");
            Verificar(await f.ContarHoldsAsync(e.SalidaId, Asiento) == 1, $"{etiqueta}: exactly one hold_asiento row exists for seat {Asiento} in the salida");
            Verificar(await f.ContarIntentosAsync([e.S12, e.S23, e.S13]) == 1, $"{etiqueta}: exactly one intent references the salida services");
            Verificar(await f.LeerContadorAsync("IC-") == antes + 1, $"{etiqueta}: the IC- counter advanced exactly once (the losing transaction rolled its increment back)");
        }
    }

    // ---------- 2. Mismo asiento, intervalos adyacentes ([1,2) y [2,3)): ambas compras tienen éxito ----------
    private static async Task AdyacentesAsync(DisponibilidadFixture f, bool primeroEsA)
    {
        var orden = primeroEsA ? "passenger A first" : "passenger B first";
        for (var i = 0; i < IteracionesAdyacentes; i++)
        {
            var e = await f.CrearSalidaAsync();
            var (a, b) = await f.CompetirAsync(i, primeroEsA,
                () => f.IntentarAsync(f.PasajeroA, [(e.S12, Asiento)], null),
                () => f.IntentarAsync(f.PasajeroB, [(e.S23, Asiento)], null));
            var etiqueta = $"adjacent {orden} #{i + 1}";
            Verificar(a.Error is null && b.Error is null, $"{etiqueta}: both passengers created an intent for seat {Asiento} (A: {a.Descripcion}, B: {b.Descripcion})");
            Verificar(a.Intento!.Intento.IntentoId != b.Intento!.Intento.IntentoId, $"{etiqueta}: the two intents are distinct");
            Verificar(await f.ContarHoldsAsync(e.SalidaId, Asiento) == 2, $"{etiqueta}: two hold_asiento rows share seat {Asiento} on non-overlapping intervals");
        }
    }

    // ---------- 3. Asiento fuera del plano: se rechaza sin persistir nada ----------
    private static async Task FueraDelPlanoAsync(DisponibilidadFixture f)
    {
        var e = await f.CrearSalidaAsync();
        foreach (var fuera in new[] { 47, 0 })
        {
            var antes = await f.LeerEstadoAsync();
            var r = await f.IntentarAsync(f.PasajeroA, [(e.S12, fuera)], null);
            Verificar(r.Error is AsientoSolicitadoNoDisponibleException { Numero: var n } && n == fuera,
                $"seat {fuera} outside the 46-seat plan is rejected with AsientoSolicitadoNoDisponibleException (observed {r.Descripcion})");
            Verificar(await f.LeerEstadoAsync() == antes,
                $"rejected seat {fuera} left intent, tramo, hold rows and the IC- counter unchanged");
        }
    }

    // ---------- 4. Misma ClaveCreacion enviada dos veces a la vez por el mismo pasajero ----------
    // Con asiento: el lock FOR UPDATE de la salida serializa y la segunda ve la clave antes de consumir el contador.
    // Sin asiento (servicio SinAsiento, sin salida): no hay lock; el duplicado falla en el índice único, la transacción
    // revierte (también el incremento del contador) y se resuelve al intento guardado. En ambos casos IC- avanza una vez.
    private static async Task ClaveConcurenteAsync(DisponibilidadFixture f, bool conAsiento, bool primeroEsA)
    {
        var tipo = conAsiento ? "seat service" : "no-seat service";
        var orden = primeroEsA ? "first request first" : "second request first";
        for (var i = 0; i < Iteraciones; i++)
        {
            var e = await f.CrearSalidaAsync();
            var servicio = conAsiento ? e.S12 : e.SinAsiento;
            var seleccion = new[] { (servicio, conAsiento ? (int?)Asiento : null) };
            var clave = Guid.NewGuid();
            var antes = await f.LeerEstadoAsync();
            var (x, y) = await f.CompetirAsync(i, primeroEsA,
                () => f.IntentarAsync(f.PasajeroA, seleccion, clave),
                () => f.IntentarAsync(f.PasajeroA, seleccion, clave));
            var etiqueta = $"same key {tipo}, {orden} #{i + 1}";
            Verificar(x.Error is null && y.Error is null, $"{etiqueta}: both concurrent calls returned an intent (first: {x.Descripcion}, second: {y.Descripcion})");
            Verificar(x.Intento!.Intento.IntentoId == y.Intento!.Intento.IntentoId, $"{etiqueta}: both calls return the same IntentoId");
            Verificar(new[] { x, y }.Count(r => r.Intento!.Reutilizado) == 1, $"{etiqueta}: exactly one call reports Reutilizado");
            Verificar(await f.ContarIntentosConClaveAsync(f.PasajeroA, clave) == 1, $"{etiqueta}: exactly one intento_compra row carries the key");
            var despues = await f.LeerEstadoAsync();
            Verificar(despues.Intentos == antes.Intentos + 1 && despues.Tramos == antes.Tramos + 1 && despues.Holds == antes.Holds + (conAsiento ? 1 : 0),
                $"{etiqueta}: one intent, one tramo and {(conAsiento ? "one hold" : "no hold")} were persisted, no duplicates");
            Verificar(despues.ContadorIntentos == antes.ContadorIntentos + 1, $"{etiqueta}: the IC- counter advanced exactly once (no gap from the rolled-back duplicate)");
        }

        // Reintento secuencial (respuesta perdida): mismo intento, sin retención ni intento nuevos y sin consumir contador.
        var s = await f.CrearSalidaAsync();
        var servicioSecuencial = conAsiento ? s.S12 : s.SinAsiento;
        var seleccionSecuencial = new[] { (servicioSecuencial, conAsiento ? (int?)Asiento : null) };
        var claveSecuencial = Guid.NewGuid();
        var primera = await f.IntentarAsync(f.PasajeroA, seleccionSecuencial, claveSecuencial);
        var estado = await f.LeerEstadoAsync();
        var repetida = await f.IntentarAsync(f.PasajeroA, seleccionSecuencial, claveSecuencial);
        Verificar(primera.Error is null && repetida.Error is null && primera.Intento!.Intento.IntentoId == repetida.Intento!.Intento.IntentoId
                && !primera.Intento.Reutilizado && repetida.Intento.Reutilizado,
            $"sequential retry with the same key ({tipo}) returns the stored intent flagged Reutilizado (first: {primera.Descripcion}, retry: {repetida.Descripcion})");
        Verificar(await f.LeerEstadoAsync() == estado, $"sequential retry ({tipo}) created no intent, tramo or hold and did not advance the IC- counter");
    }

    // ---------- 5. Misma clave con otra selección: ClaveCreacionReutilizadaException y nada nuevo ----------
    private static async Task ClaveConOtraSeleccionAsync(DisponibilidadFixture f)
    {
        var e = await f.CrearSalidaAsync();
        var clave = Guid.NewGuid();
        var original = await f.IntentarAsync(f.PasajeroA, [(e.S12, 3)], clave);
        Verificar(original.Error is null && !original.Intento!.Reutilizado, $"the first request with a new key creates the intent (observed {original.Descripcion})");
        var antes = await f.LeerEstadoAsync();

        var otroServicio = await f.IntentarAsync(f.PasajeroA, [(e.S13, 3)], clave);
        Verificar(otroServicio.Error is ClaveCreacionReutilizadaException,
            $"the same key with a different service is rejected with ClaveCreacionReutilizadaException (observed {otroServicio.Descripcion})");
        var otroAsiento = await f.IntentarAsync(f.PasajeroA, [(e.S12, 4)], clave);
        Verificar(otroAsiento.Error is ClaveCreacionReutilizadaException,
            $"the same key with a different seat is rejected with ClaveCreacionReutilizadaException (observed {otroAsiento.Descripcion})");
        Verificar(await f.LeerEstadoAsync() == antes, "rejected key reuse persisted no intent, tramo or hold and did not advance the IC- counter");
        Verificar(await f.ContarHoldsAsync(e.SalidaId, 4) == 0, "rejected key reuse did not reserve the other seat");

        var otroPasajero = await f.IntentarAsync(f.PasajeroB, [(e.S23, 3)], clave);
        Verificar(otroPasajero.Error is null && !otroPasajero.Intento!.Reutilizado && otroPasajero.Intento.Intento.IntentoId != original.Intento!.Intento.IntentoId,
            $"the same key from another passenger is independent (unique per passenger; observed {otroPasajero.Descripcion})");
    }

    // ---------- 6. Consulta de asientos con datos reales (AsientosServicioService + AsientosServicioRepository) ----------
    private static async Task PlanoDeAsientosAsync(DisponibilidadFixture f)
    {
        var e = await f.CrearSalidaAsync();
        var otra = await f.CrearSalidaAsync();
        var activo = await f.IntentarAsync(f.PasajeroA, [(e.S12, 5)], null);
        Verificar(activo.Error is null, $"seat map fixture: an active hold on seat 5 of [1,2) was created (observed {activo.Descripcion})");
        await f.SembrarHoldVencidoAsync(e.SalidaId, e.S12, 6);

        async Task<AsientosServicioDto> Consultar(string servicioId)
        {
            await using var contexto = DisponibilidadFixture.Crear(f.Conexion);
            return await new AsientosServicioService(new AsientosServicioRepository(contexto), TimeProvider.System).ConsultarAsync(servicioId);
        }
        static bool Libre(AsientosServicioDto plano, int numero) => plano.Asientos.Single(a => a.Numero == numero).Disponible;

        var propio = await Consultar(e.S12);
        Verificar(propio.SalidaId == e.SalidaId && propio.Asientos.Count == 46 && propio.Asientos.Select(a => a.Numero).SequenceEqual(Enumerable.Range(1, 46)),
            "seat map returns the 46 seats of VE-46 ordered by number");
        Verificar(!Libre(propio, 5), "an active hold on [1,2) shows seat 5 unavailable for the same interval");
        Verificar(!Libre(await Consultar(e.S13), 5), "an active hold on [1,2) shows seat 5 unavailable for the overlapping interval [1,3)");
        Verificar(Libre(await Consultar(e.S23), 5), "an active hold on [1,2) leaves seat 5 available for the adjacent interval [2,3)");
        Verificar(Libre(await Consultar(otra.S12), 5), "an active hold on another salida does not affect seat 5");
        Verificar(Libre(propio, 6) && Libre(await Consultar(e.S13), 6), "an expired hold does not block seat 6");
        Verificar(propio.Asientos.Count(a => !a.Disponible) == 1, "only the active hold makes a seat unavailable");

        var sinPlano = false;
        try { await Consultar(e.SinAsiento); }
        catch (ServicioSinPlanoAsientosException) { sinPlano = true; }
        Verificar(sinPlano, "a no-seat service has no seat plan (ServicioSinPlanoAsientosException)");
        var inexistente = false;
        try { await Consultar(Guid.NewGuid().ToString("D")); }
        catch (KeyNotFoundException) { inexistente = true; }
        Verificar(inexistente, "an unknown service is reported as not found");
    }

    // ---------- 7. Servicio cuyos órdenes no corresponden a las paradas de su tramo: se rechaza antes de escribir ----------
    // El servicio tiene el tramo A-C pero los órdenes [1,2) (A-B): la validación de ocurrencias de parada lo rechaza antes
    // de consumir el contador, crear el intento o retener el asiento.
    private static async Task ServicioMalMapeadoAsync(DisponibilidadFixture f)
    {
        var e = await f.CrearSalidaAsync();
        var malMapeado = await f.AgregarServicioAsync(e.SalidaId, f.T13, embarque: 1, desembarque: 2);
        var antes = await f.LeerEstadoAsync();
        var r = await f.IntentarAsync(f.PasajeroA, [(malMapeado, Asiento)], null);
        Verificar(r.Error is AsientoNoDisponibleException,
            $"a service whose orders do not map to its tramo's stops is refused with AsientoNoDisponibleException (observed {r.Descripcion})");
        Verificar(await f.LeerEstadoAsync() == antes && await f.ContarHoldsAsync(e.SalidaId, Asiento) == 0,
            "the refused mismapped service wrote no intent, tramo or hold and did not advance the IC- counter");
    }

    // ---------- 8. ck_servicio_rango_paradas: el esquema rechaza embarque >= desembarque ----------
    private static async Task RangoDeParadasDelServicioAsync(DisponibilidadFixture f)
    {
        var e = await f.CrearSalidaAsync();
        foreach (var (embarque, desembarque) in new[] { (3, 2), (2, 2) })
        {
            var rechazado = false;
            try { await f.AgregarServicioAsync(e.SalidaId, f.T12, embarque, desembarque); }
            catch (DbUpdateException) { rechazado = true; }
            Verificar(rechazado, $"ck_servicio_rango_paradas rejects a service with boarding order {embarque} and alighting order {desembarque}");
        }
    }

    private static void Verificar(bool condicion, string afirmacion)
    {
        if (!condicion) throw new HarnessFailure(afirmacion);
        Console.WriteLine($"PASS: {afirmacion}");
    }
}

sealed record EscenarioSalida(string SalidaId, string S12, string S23, string S13, string SinAsiento);

sealed record EstadoIntentos(int Intentos, int Tramos, int Holds, int ContadorIntentos);

sealed record ResultadoCreacion(CreacionIntento? Intento, Exception? Error)
{
    // Solo tipos e identificadores: nunca mensajes de excepción con datos o credenciales.
    public string Descripcion => Error is null ? $"created {Intento!.Intento.IntentoId}{(Intento.Reutilizado ? " (reused)" : "")}" : Error.GetType().Name;
}

sealed class DisponibilidadFixture
{
    public required string Conexion { get; init; }
    public required string PasajeroA { get; init; }
    public required string PasajeroB { get; init; }
    public required string PasajeroAId { get; init; }
    public required string P1 { get; init; }
    public required string P2 { get; init; }
    public required string P3 { get; init; }
    public required string T12 { get; init; }
    public required string T23 { get; init; }
    public required string T13 { get; init; }

    public static BerrutiDbContext Crear(string conexion) =>
        new(new DbContextOptionsBuilder<BerrutiDbContext>().UseMySQL(conexion).AddInterceptors(new EsperaBloqueoInterceptor()).Options);

    public static async Task<DisponibilidadFixture> CrearAsync(string conexion, string contrasena)
    {
        var sufijo = Guid.NewGuid().ToString("N")[..12];
        await using var contexto = Crear(conexion);
        var paradas = new[] { "Disp A " + sufijo, "Disp B " + sufijo, "Disp C " + sufijo }.Select(n => new Parada { Nombre = n }).ToArray();
        contexto.Paradas.AddRange(paradas);
        var tramos = new[]
        {
            new Tramo { OrigenId = paradas[0].Id, DestinoId = paradas[1].Id },
            new Tramo { OrigenId = paradas[1].Id, DestinoId = paradas[2].Id },
            new Tramo { OrigenId = paradas[0].Id, DestinoId = paradas[2].Id }
        };
        contexto.Tramos.AddRange(tramos);
        await contexto.SaveChangesAsync();

        var cuentas = new CuentasRepository(contexto, new ContadoresRepository(contexto, new Correlativo()), new PasswordHasher<Usuario>());
        var rol = await contexto.Roles.FirstOrDefaultAsync(r => r.Nombre == nameof(RolIngreso.Pasajero)) ?? await cuentas.CrearRolAsync(RolIngreso.Pasajero);
        var a = await cuentas.CrearUsuarioAsync("Prueba", $"pasajero.disp.a.{sufijo}@example.test", contrasena, rol.Identificador);
        var b = await cuentas.CrearUsuarioAsync("Prueba", $"pasajero.disp.b.{sufijo}@example.test", contrasena, rol.Identificador);
        return new DisponibilidadFixture
        {
            Conexion = conexion, PasajeroA = a.IdentificadorPublico, PasajeroB = b.IdentificadorPublico, PasajeroAId = a.Identificador,
            P1 = paradas[0].Id, P2 = paradas[1].Id, P3 = paradas[2].Id, T12 = tramos[0].Id, T23 = tramos[1].Id, T13 = tramos[2].Id
        };
    }

    // Salida nueva de VE-46 con tres ocurrencias de parada (1=A, 2=B, 3=C), servicios [1,2), [2,3) y [1,3) de asignación automática
    // y un servicio SinAsiento (sin salida) sobre el tramo A-B.
    public async Task<EscenarioSalida> CrearSalidaAsync()
    {
        await using var contexto = Crear(Conexion);
        await using var transaccion = await contexto.Database.BeginTransactionAsync();
        var contadores = new ContadoresRepository(contexto, new Correlativo());
        var vehiculo = await contexto.Vehiculos.AsNoTracking().SingleAsync(v => v.Id == "VE-46");
        var fecha = DateOnly.FromDateTime(DateTime.UtcNow);
        var salida = new Salida { Id = await contadores.IncrementarAsync("SA-"), Fecha = fecha, VehiculoId = vehiculo.Id };
        var dia = fecha.ToDateTime(TimeOnly.MinValue);
        Servicio Auto(string tramoId, int desde, int hasta, int horaSalida, int horaLlegada) => new()
        {
            TramoId = tramoId, Salida = dia.AddHours(horaSalida), Llegada = dia.AddHours(horaLlegada), Capacidad = vehiculo.CantidadAsientos,
            PoliticaAsiento = PoliticaAsiento.AsignacionAutomatica, SalidaId = salida.Id, OrdenEmbarque = desde, OrdenDesembarque = hasta
        };
        var s12 = Auto(T12, 1, 2, 8, 9);
        var s23 = Auto(T23, 2, 3, 10, 11);
        var s13 = Auto(T13, 1, 3, 8, 11);
        var sinAsiento = new Servicio
        {
            TramoId = T12, Salida = dia.AddHours(12), Llegada = dia.AddHours(13), Capacidad = 10, PoliticaAsiento = PoliticaAsiento.SinAsiento
        };
        contexto.Salidas.Add(salida);
        contexto.ParadasSalida.AddRange(
            new ParadaSalida { SalidaId = salida.Id, Orden = 1, ParadaId = P1 },
            new ParadaSalida { SalidaId = salida.Id, Orden = 2, ParadaId = P2 },
            new ParadaSalida { SalidaId = salida.Id, Orden = 3, ParadaId = P3 });
        contexto.AsientosSalida.AddRange(InventarioSalida.CrearAsientos(salida, vehiculo));
        contexto.Servicios.AddRange(s12, s23, s13, sinAsiento);
        await contexto.SaveChangesAsync();
        await transaccion.CommitAsync();
        return new EscenarioSalida(salida.Id, s12.Id, s23.Id, s13.Id, sinAsiento.Id);
    }

    // Agrega a una salida existente un servicio de asignación automática con los órdenes indicados (sin validarlos).
    public async Task<string> AgregarServicioAsync(string salidaId, string tramoId, int embarque, int desembarque)
    {
        await using var contexto = Crear(Conexion);
        var dia = DateOnly.FromDateTime(DateTime.UtcNow).ToDateTime(TimeOnly.MinValue);
        var servicio = new Servicio
        {
            TramoId = tramoId, Salida = dia.AddHours(14), Llegada = dia.AddHours(15), Capacidad = 46,
            PoliticaAsiento = PoliticaAsiento.AsignacionAutomatica, SalidaId = salidaId, OrdenEmbarque = embarque, OrdenDesembarque = desembarque
        };
        contexto.Servicios.Add(servicio);
        await contexto.SaveChangesAsync();
        return servicio.Id;
    }

    // Camino de producción: IntentosCompraRepository.CrearAsync con un itinerario de los servicios indicados, en ese orden.
    // Captura la excepción en el resultado: las comprobaciones deciden si el error es el esperado.
    public async Task<ResultadoCreacion> IntentarAsync(string pasajero, IReadOnlyList<(string ServicioId, int? Asiento)> seleccion, Guid? clave)
    {
        try
        {
            await using var contexto = Crear(Conexion);
            var repositorio = new IntentosCompraRepository(contexto, new ContadoresRepository(contexto, new Correlativo()),
                new ParametrosCompra { HoldMinutos = 15 }, TimeProvider.System);
            var actuales = (await repositorio.BuscarServiciosAsync(seleccion.Select(s => s.ServicioId).ToArray()))
                .ToDictionary(s => s.Servicio.Id, StringComparer.Ordinal);
            var tramos = seleccion.Select((s, indice) =>
            {
                var actual = actuales[s.ServicioId];
                return new TramoItinerarioDto
                {
                    Orden = indice + 1, ServicioId = s.ServicioId, TramoId = actual.Servicio.TramoId,
                    Origen = new ParadaDto { Id = actual.OrigenId, Nombre = "Disp origen" },
                    Destino = new ParadaDto { Id = actual.DestinoId, Nombre = "Disp destino" },
                    Salida = actual.Servicio.Salida, Llegada = actual.Servicio.Llegada, Importe = 100m,
                    PoliticaAsiento = actual.Servicio.PoliticaAsiento
                };
            }).ToList();
            var itinerario = new ItinerarioDto
            {
                Salida = tramos[0].Salida, Llegada = tramos[^1].Llegada, PrecioTotal = tramos.Sum(t => t.Importe), Tramos = tramos
            };
            var asientos = seleccion.Select((s, indice) => (Orden: indice + 1, s.Asiento)).Where(s => s.Asiento.HasValue)
                .ToDictionary(s => s.Orden, s => s.Asiento!.Value);
            return new ResultadoCreacion(await repositorio.CrearAsync(pasajero, itinerario, new SolicitudReserva(asientos, clave)), null);
        }
        catch (Exception e)
        {
            return new ResultadoCreacion(null, e);
        }
    }

    // Lanza las dos acciones a la vez desde una barrera común; la segunda en arrancar se desfasa 0..16 ms para recorrer
    // solapamientos distintos. primeroEsA elige cuál de las dos acciones arranca primero; el resultado conserva el orden (A, B).
    public async Task<(ResultadoCreacion A, ResultadoCreacion B)> CompetirAsync(
        int iteracion, bool primeroEsA, Func<Task<ResultadoCreacion>> accionA, Func<Task<ResultadoCreacion>> accionB)
    {
        var desfase = TimeSpan.FromMilliseconds(iteracion % 5 * 4);
        var inicio = new TaskCompletionSource();
        async Task<ResultadoCreacion> Despues(Func<Task<ResultadoCreacion>> accion, bool conDesfase)
        {
            await inicio.Task;
            if (conDesfase && desfase > TimeSpan.Zero) await Task.Delay(desfase);
            return await accion();
        }
        var a = Task.Run(() => Despues(accionA, !primeroEsA));
        var b = Task.Run(() => Despues(accionB, primeroEsA));
        inicio.SetResult();
        return (await a, await b);
    }

    public async Task<int> ContarHoldsAsync(string salidaId, int asiento)
    {
        await using var contexto = Crear(Conexion);
        return await contexto.HoldsAsiento.AsNoTracking().CountAsync(h => h.SalidaId == salidaId && h.NumeroAsiento == asiento);
    }

    public async Task<int> ContarIntentosAsync(IReadOnlyCollection<string> servicioIds)
    {
        await using var contexto = Crear(Conexion);
        return await contexto.TramosIntentoCompra.AsNoTracking().Where(t => servicioIds.Contains(t.ServicioId)).Select(t => t.IntentoId).Distinct().CountAsync();
    }

    public async Task<int> ContarIntentosConClaveAsync(string pasajeroPublico, Guid clave)
    {
        await using var contexto = Crear(Conexion);
        var usuarioId = await contexto.Usuarios.AsNoTracking().Where(u => u.IdentificadorPublico == pasajeroPublico).Select(u => u.Identificador).SingleAsync();
        return await contexto.IntentosCompra.AsNoTracking().CountAsync(i => i.UsuarioId == usuarioId && i.ClaveCreacion == clave);
    }

    public async Task<int> LeerContadorAsync(string prefijo)
    {
        await using var contexto = Crear(Conexion);
        return await contexto.Contadores.AsNoTracking().Where(c => c.Prefijo == prefijo).Select(c => c.Ultimo).SingleAsync();
    }

    public async Task<EstadoIntentos> LeerEstadoAsync()
    {
        await using var contexto = Crear(Conexion);
        return new EstadoIntentos(
            await contexto.IntentosCompra.AsNoTracking().CountAsync(),
            await contexto.TramosIntentoCompra.AsNoTracking().CountAsync(),
            await contexto.HoldsAsiento.AsNoTracking().CountAsync(),
            await contexto.Contadores.AsNoTracking().Where(c => c.Prefijo == "IC-").Select(c => c.Ultimo).SingleAsync());
    }

    // Un intento del pasajero A con un tramo y un hold vencido hace 30 minutos sobre el asiento indicado de [1,2).
    public async Task SembrarHoldVencidoAsync(string salidaId, string servicioId, int asiento)
    {
        await using var contexto = Crear(Conexion);
        await using var transaccion = await contexto.Database.BeginTransactionAsync();
        var contadores = new ContadoresRepository(contexto, new Correlativo());
        var servicio = await contexto.Servicios.AsNoTracking().SingleAsync(s => s.Id == servicioId);
        var vence = Truncar(DateTime.UtcNow.AddMinutes(-30));
        var intento = new IntentoCompra { Id = await contadores.IncrementarAsync("IC-"), UsuarioId = PasajeroAId, CreadoUtc = Truncar(vence.AddMinutes(-15)), HoldVenceUtc = vence };
        contexto.IntentosCompra.Add(intento);
        contexto.TramosIntentoCompra.Add(new TramoIntentoCompra
        {
            IntentoId = intento.Id, Orden = 1, ServicioId = servicioId, TramoId = servicio.TramoId, OrigenId = P1, OrigenNombre = "Disp origen",
            DestinoId = P2, DestinoNombre = "Disp destino", Salida = servicio.Salida, Llegada = servicio.Llegada, Importe = 100m,
            PoliticaAsiento = PoliticaAsiento.AsignacionAutomatica, NumeroAsiento = asiento, SalidaId = salidaId, OrdenEmbarque = 1, OrdenDesembarque = 2
        });
        contexto.HoldsAsiento.Add(new HoldAsiento { IntentoId = intento.Id, Orden = 1, SalidaId = salidaId, NumeroAsiento = asiento, OrdenEmbarque = 1, OrdenDesembarque = 2 });
        await contexto.SaveChangesAsync();
        await transaccion.CommitAsync();
    }

    private static DateTime Truncar(DateTime utc) => DateTime.SpecifyKind(new DateTime(utc.Ticks - utc.Ticks % 10, DateTimeKind.Utc), DateTimeKind.Utc);
}
