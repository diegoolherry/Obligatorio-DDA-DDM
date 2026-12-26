using API_Berruti.Data;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Repositories.Operational;
using API_Berruti.Services.Identifiers;
using API_Berruti.Services.Operational;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

// Cancelación de un intento de compra (feature odd/tasks/cancelar-intento-compra.md, T2b, S5/S6): comprobaciones contra
// MySQL real de CancelacionesIntentoRepository.ExpirarHoldAsync a través de su método público, leyendo después lo guardado.
// Reutilizan DisponibilidadFixture (paradas, salida de VE-46, servicios [1,2), [2,3), [1,3) y dos pasajeros con sufijos únicos)
// y, para el orden inverso con PagosRepository.ReservarAsync, el fixture externo de PurchaseFixture (cotización real).
// Las filas se conservan: no hay limpieza. Cada contexto usa el EsperaBloqueoInterceptor de la API (espera de bloqueo de 3 s).
static class CancelacionIntentoChecks
{
    private static readonly EstadoPago[] EstadosVivos =
        [EstadoPago.Pendiente, EstadoPago.Desconocido, EstadoPago.Aprobado, EstadoPago.DevolucionPendiente];

    public static async Task EjecutarAsync(PurchaseFixture compra, string contrasena)
    {
        var f = await DisponibilidadFixture.CrearAsync(compra.ConnectionString, contrasena);
        var e = await f.CrearSalidaAsync();
        var asiento = 1;
        await SinPagoLiberaAsientoAsync(f, e, asiento++);
        asiento = await PagosVivosYCompraRechazanAsync(f, e, asiento);
        asiento = await PagosTerminalesPermitenAsync(f, e, asiento);
        await PasajeroAjenoAsync(f, e, asiento++);
        await HoldVencidoAsync(f, e, asiento++);
        await PagoVivoBajoLockAsync(f, e, asiento++);
        await LockSinCambiosAsync(f, e, asiento++);
        await ConfirmacionBajoLockAsync(f, e, asiento++);
        await CancelarLuegoReservarAsync(compra);
    }

    // ---------- (a) Sin pago: el hold vence ahora y el asiento queda libre para otro pasajero ----------
    private static async Task SinPagoLiberaAsientoAsync(DisponibilidadFixture f, EscenarioSalida e, int asiento)
    {
        var intento = await CrearIntentoAsync(f, f.PasajeroA, e.S12, asiento);
        var antes = await LeerAsync(f, intento);
        Verificar(antes.HoldVenceUtc > DateTime.UtcNow, "cancel (a): the new intent has a live hold before cancelling");
        var bloqueado = await f.IntentarAsync(f.PasajeroB, [(e.S12, asiento)], null);
        Verificar(bloqueado.Error is AsientoSolicitadoNoDisponibleException { Numero: var n } && n == asiento,
            $"cancel (a): before cancelling, another passenger cannot take seat {asiento} (observed {bloqueado.Descripcion})");

        var error = await CancelarAsync(f, f.PasajeroA, intento);
        Verificar(error is null, $"cancel (a): cancelling an intent without payment succeeds (observed {Nombre(error)})");
        var despues = await LeerAsync(f, intento);
        Verificar(despues.HoldVenceUtc <= DateTime.UtcNow && despues.HoldVenceUtc > antes.CreadoUtc,
            "cancel (a): the stored hold_vence_utc is now in the past and still after creado_utc (ck_intento_compra_plazo)");
        Verificar(despues.CreadoUtc == antes.CreadoUtc && despues.Pagos.Count == 0 && !despues.TieneCompra,
            "cancel (a): creado_utc is unchanged and no payment or purchase was created");
        var nuevo = await f.IntentarAsync(f.PasajeroB, [(e.S12, asiento)], null);
        Verificar(nuevo.Error is null && nuevo.Intento!.Intento.IntentoId != intento,
            $"cancel (a): after cancelling, another passenger creates a new intent on the same seat {asiento} (observed {nuevo.Descripcion})");
    }

    // ---------- (b) Pago vivo (Pendiente/Desconocido/Aprobado/DevolucionPendiente) o compra: se rechaza sin cambios ----------
    private static async Task<int> PagosVivosYCompraRechazanAsync(DisponibilidadFixture f, EscenarioSalida e, int asiento)
    {
        foreach (var estado in EstadosVivos)
        {
            var intento = await CrearIntentoAsync(f, f.PasajeroA, e.S12, asiento++);
            await SembrarPagoAsync(f, intento, estado, conCompra: false);
            await RechazaSinCambiosAsync(f, intento, $"cancel (b): a {estado} payment");
        }

        var rechazadoConImporte = await CrearIntentoAsync(f, f.PasajeroA, e.S12, asiento++);
        await SembrarPagoAsync(f, rechazadoConImporte, EstadoPago.Rechazado, conCompra: false, importePagado: 100m);
        await RechazaSinCambiosAsync(f, rechazadoConImporte, "cancel (b): a Rechazado payment with ImportePagado > 0");

        var conCompra = await CrearIntentoAsync(f, f.PasajeroA, e.S12, asiento++);
        await SembrarPagoAsync(f, conCompra, EstadoPago.Aprobado, conCompra: true);
        await RechazaSinCambiosAsync(f, conCompra, "cancel (b): an approved payment with a confirmed purchase");

        // Pago Devuelto con ImportePagado = ImporteEsperado (válido por ck_pago_importes): el guard de pagos no lo rechaza,
        // así que solo el guard de Compra impide cancelar.
        var devueltoConCompra = await CrearIntentoAsync(f, f.PasajeroA, e.S12, asiento++);
        await SembrarPagoAsync(f, devueltoConCompra, EstadoPago.Devuelto, conCompra: true, importePagado: 100m);
        await RechazaSinCambiosAsync(f, devueltoConCompra, "cancel (b): a Devuelto payment (ImportePagado = ImporteEsperado) with a confirmed purchase");
        return asiento;
    }

    private static async Task RechazaSinCambiosAsync(DisponibilidadFixture f, string intento, string etiqueta)
    {
        var antes = await LeerAsync(f, intento);
        var error = await CancelarAsync(f, f.PasajeroA, intento);
        Verificar(error is CancelacionIntentoNoPermitidaException,
            $"{etiqueta} is refused with CancelacionIntentoNoPermitidaException (observed {Nombre(error)})");
        Verificar(await LeerAsync(f, intento) == antes,
            $"{etiqueta} left hold_vence_utc, the payment rows and the purchase unchanged");
    }

    // ---------- (c) Pago Rechazado o Devuelto: no cuenta como vivo, el hold vence ----------
    private static async Task<int> PagosTerminalesPermitenAsync(DisponibilidadFixture f, EscenarioSalida e, int asiento)
    {
        foreach (var estado in new[] { EstadoPago.Rechazado, EstadoPago.Devuelto })
        {
            var intento = await CrearIntentoAsync(f, f.PasajeroA, e.S12, asiento++);
            await SembrarPagoAsync(f, intento, estado, conCompra: false);
            var antes = await LeerAsync(f, intento);
            var error = await CancelarAsync(f, f.PasajeroA, intento);
            var despues = await LeerAsync(f, intento);
            Verificar(error is null && despues.HoldVenceUtc <= DateTime.UtcNow && despues.HoldVenceUtc < antes.HoldVenceUtc,
                $"cancel (c): a {estado} payment does not block cancelling and the hold expires (observed {Nombre(error)})");
            Verificar(despues.Pagos.SequenceEqual(antes.Pagos) && !despues.TieneCompra,
                $"cancel (c): the {estado} payment row is unchanged by the cancellation");
        }
        return asiento;
    }

    // ---------- (d) Pasajero ajeno: KeyNotFoundException y nada cambia ----------
    private static async Task PasajeroAjenoAsync(DisponibilidadFixture f, EscenarioSalida e, int asiento)
    {
        var intento = await CrearIntentoAsync(f, f.PasajeroA, e.S12, asiento);
        var antes = await LeerAsync(f, intento);
        var error = await CancelarAsync(f, f.PasajeroB, intento);
        Verificar(error is KeyNotFoundException, $"cancel (d): a foreign passenger gets KeyNotFoundException (observed {Nombre(error)})");
        Verificar(await LeerAsync(f, intento) == antes, "cancel (d): the foreign cancellation left the hold unchanged");
        var inexistente = await CancelarAsync(f, f.PasajeroA, "IC-99999");
        Verificar(inexistente is KeyNotFoundException, $"cancel (d): an unknown intent gets KeyNotFoundException (observed {Nombre(inexistente)})");
    }

    // ---------- (e) Hold ya vencido: sin cambio y sin error ----------
    private static async Task HoldVencidoAsync(DisponibilidadFixture f, EscenarioSalida e, int asiento)
    {
        var intento = await CrearIntentoAsync(f, f.PasajeroA, e.S12, asiento);
        await using (var contexto = DisponibilidadFixture.Crear(f.Conexion))
        {
            var creado = Truncar(DateTime.UtcNow.AddMinutes(-30));
            var vence = Truncar(DateTime.UtcNow.AddMinutes(-15));
            await contexto.IntentosCompra.Where(i => i.Id == intento)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.CreadoUtc, creado).SetProperty(i => i.HoldVenceUtc, vence));
        }
        var antes = await LeerAsync(f, intento);
        Verificar(antes.HoldVenceUtc < DateTime.UtcNow, "cancel (e): fixture intent has an already expired hold");
        var error = await CancelarAsync(f, f.PasajeroA, intento);
        Verificar(error is null, $"cancel (e): cancelling an already expired hold does not fail (observed {Nombre(error)})");
        Verificar(await LeerAsync(f, intento) == antes, "cancel (e): an already expired hold is left exactly as it was");
    }

    // ---------- (f) Concurrencia, orden 1: el lock FOR UPDATE de pagos va primero ----------
    // Una transacción toma SELECT ... FOR UPDATE sobre intento_compra (como PagosRepository.ReservarAsync) e inserta un pago
    // Pendiente antes de confirmar. La cancelación concurrente debe esperar el lock y rechazarse al verlo: nunca vence el hold.
    private static async Task PagoVivoBajoLockAsync(DisponibilidadFixture f, EscenarioSalida e, int asiento)
    {
        var intento = await CrearIntentoAsync(f, f.PasajeroA, e.S12, asiento);
        var antes = await LeerAsync(f, intento);
        await using var contextoPago = DisponibilidadFixture.Crear(f.Conexion);
        await using var tx = await contextoPago.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        await BloquearAsync(contextoPago, tx, intento);

        var cancelacion = Task.Run(() => CancelarAsync(f, f.PasajeroA, intento));
        var termino = await Task.WhenAny(cancelacion, Task.Delay(TimeSpan.FromMilliseconds(800))) == cancelacion;
        Verificar(!termino, "cancel (f): while another transaction holds FOR UPDATE on the intent, the cancellation waits");

        var pagoId = await new ContadoresRepository(contextoPago, new Correlativo()).IncrementarAsync("PG-");
        contextoPago.Set<Pago>().Add(NuevoPago(pagoId, intento, EstadoPago.Pendiente));
        await contextoPago.SaveChangesAsync();
        await tx.CommitAsync();

        var error = await ConTiempoAsync(cancelacion);
        Verificar(error is CancelacionIntentoNoPermitidaException,
            $"cancel (f): after the payment commits, the waiting cancellation is refused with CancelacionIntentoNoPermitidaException (observed {Nombre(error)})");
        var despues = await LeerAsync(f, intento);
        Verificar(despues.HoldVenceUtc == antes.HoldVenceUtc && despues.Pagos.Count == 1 && despues.Pagos[0].StartsWith($"{pagoId}|Pendiente", StringComparison.Ordinal),
            "cancel (f): the hold of an intent that got a live payment was never expired and the Pendiente payment is intact");
    }

    // Serialización con la confirmación de compra: la transacción con el lock (como ConfirmacionesCompraRepository.ConciliarAsync)
    // confirma un pago Aprobado y la Compra; la cancelación que esperaba debe rechazarse sin vencer el hold.
    private static async Task ConfirmacionBajoLockAsync(DisponibilidadFixture f, EscenarioSalida e, int asiento)
    {
        var intento = await CrearIntentoAsync(f, f.PasajeroA, e.S12, asiento);
        var antes = await LeerAsync(f, intento);
        await using var contexto = DisponibilidadFixture.Crear(f.Conexion);
        await using var tx = await contexto.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        await BloquearAsync(contexto, tx, intento);

        var cancelacion = Task.Run(() => CancelarAsync(f, f.PasajeroA, intento));
        var termino = await Task.WhenAny(cancelacion, Task.Delay(TimeSpan.FromMilliseconds(800))) == cancelacion;
        Verificar(!termino, "cancel (g): while a confirmation transaction holds FOR UPDATE on the intent, the cancellation waits");

        await InsertarPagoYCompraAsync(contexto, intento, EstadoPago.Aprobado, conCompra: true, importePagado: null);
        await tx.CommitAsync();

        var error = await ConTiempoAsync(cancelacion);
        Verificar(error is CancelacionIntentoNoPermitidaException,
            $"cancel (g): after the confirmation commits, the waiting cancellation is refused with CancelacionIntentoNoPermitidaException (observed {Nombre(error)})");
        var despues = await LeerAsync(f, intento);
        Verificar(despues.HoldVenceUtc == antes.HoldVenceUtc && despues.TieneCompra && despues.Pagos.Count == 1
                && despues.Pagos[0].Contains("|Aprobado|", StringComparison.Ordinal),
            "cancel (g): the hold of a confirmed purchase was never expired and the Aprobado payment and Compra are intact");
    }

    // Control del anterior: si la transacción que tiene el lock confirma sin crear pago, la cancelación espera y luego vence el hold.
    private static async Task LockSinCambiosAsync(DisponibilidadFixture f, EscenarioSalida e, int asiento)
    {
        var intento = await CrearIntentoAsync(f, f.PasajeroA, e.S12, asiento);
        await using var contextoLock = DisponibilidadFixture.Crear(f.Conexion);
        await using var tx = await contextoLock.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        await BloquearAsync(contextoLock, tx, intento);
        var cancelacion = Task.Run(() => CancelarAsync(f, f.PasajeroA, intento));
        var termino = await Task.WhenAny(cancelacion, Task.Delay(TimeSpan.FromMilliseconds(800))) == cancelacion;
        Verificar(!termino, "cancel (f) control: the cancellation waits for the lock when the other transaction creates no payment");
        await tx.CommitAsync();
        var error = await ConTiempoAsync(cancelacion);
        Verificar(error is null && (await LeerAsync(f, intento)).HoldVenceUtc <= DateTime.UtcNow,
            $"cancel (f) control: once the lock is released without a payment, the cancellation expires the hold (observed {Nombre(error)})");
    }

    // ---------- (f) Concurrencia, orden inverso: cancelar primero, luego iniciar el pago ----------
    // Cotización real (servicios del fixture externo). Una vez confirmada la cancelación, PagosRepository.ReservarAsync de ese
    // intento falla con CotizacionNoDisponibleException y no crea pago. Control: un segundo intento sin cancelar sí reserva
    // (pago Desconocido) y entonces la cancelación se rechaza con el pago real creado por producción.
    private static async Task CancelarLuegoReservarAsync(PurchaseFixture compra)
    {
        var cancelado = await CotizarAsync(compra);
        var antes = await LeerPagosYHoldAsync(compra.ConnectionString, cancelado.IntentoId);
        Verificar(antes.Pagos == 0, "cancel (f) reverse: the quoted intent has no payment before cancelling");
        var error = await CancelarAsync(compra.ConnectionString, compra.Pasajero, cancelado.IntentoId);
        Verificar(error is null, $"cancel (f) reverse: cancelling the quoted intent succeeds (observed {Nombre(error)})");
        await Task.Delay(20);
        Exception? reserva = null;
        try { await ReservarAsync(compra.ConnectionString, compra.Pasajero, cancelado); }
        catch (Exception ex) { reserva = ex; }
        Verificar(reserva is CotizacionNoDisponibleException,
            $"cancel (f) reverse: after the cancellation commits, PagosRepository.ReservarAsync fails with CotizacionNoDisponibleException (observed {Nombre(reserva)})");
        var despues = await LeerPagosYHoldAsync(compra.ConnectionString, cancelado.IntentoId);
        Verificar(despues.Pagos == 0 && despues.Hold <= DateTime.UtcNow && despues.Hold < antes.Hold,
            "cancel (f) reverse: no payment was created and the hold stays expired");

        var vivo = await CotizarAsync(compra);
        var registro = await ReservarAsync(compra.ConnectionString, compra.Pasajero, vivo);
        Verificar(registro.EsNuevo && registro.Pago.Estado == EstadoPago.Desconocido,
            "cancel (f) reverse control: an uncancelled quoted intent does reserve a payment");
        var rechazo = await CancelarAsync(compra.ConnectionString, compra.Pasajero, vivo.IntentoId);
        var estado = await LeerPagosYHoldAsync(compra.ConnectionString, vivo.IntentoId);
        Verificar(rechazo is CancelacionIntentoNoPermitidaException && estado.Pagos == 1 && estado.Hold > DateTime.UtcNow,
            $"cancel (f) reverse control: once the payment exists the cancellation is refused and the hold stays live (observed {Nombre(rechazo)})");
    }

    // ---------- Ayudantes ----------

    private static async Task<string> CrearIntentoAsync(DisponibilidadFixture f, string pasajero, string servicio, int asiento)
    {
        var r = await f.IntentarAsync(pasajero, [(servicio, asiento)], null);
        if (r.Error is not null) throw new HarnessFailure($"fixture intent for seat {asiento} could not be created ({r.Descripcion})");
        return r.Intento!.Intento.IntentoId;
    }

    private static Task<Exception?> CancelarAsync(DisponibilidadFixture f, string pasajero, string intento) =>
        CancelarAsync(f.Conexion, pasajero, intento);

    // Devuelve la excepción en vez de lanzarla: cada comprobación decide si es la esperada.
    private static async Task<Exception?> CancelarAsync(string conexion, string pasajero, string intento)
    {
        try
        {
            await using var contexto = DisponibilidadFixture.Crear(conexion);
            var intentos = new IntentosCompraRepository(contexto, new ContadoresRepository(contexto, new Correlativo()),
                new ParametrosCompra { HoldMinutos = 15 }, TimeProvider.System);
            await new CancelacionesIntentoRepository(contexto, intentos, TimeProvider.System).ExpirarHoldAsync(pasajero, intento);
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    private static async Task<Exception?> ConTiempoAsync(Task<Exception?> tarea)
    {
        if (await Task.WhenAny(tarea, Task.Delay(TimeSpan.FromSeconds(15))) != tarea)
            throw new HarnessFailure("cancel (f): the waiting cancellation did not finish after the lock was released");
        return await tarea;
    }

    private static async Task BloquearAsync(BerrutiDbContext contexto, IDbContextTransaction tx, string intento)
    {
        await using var comando = contexto.Database.GetDbConnection().CreateCommand();
        comando.Transaction = tx.GetDbTransaction();
        comando.CommandText = "SELECT intento_id FROM intento_compra WHERE intento_id = @id FOR UPDATE";
        var parametro = comando.CreateParameter();
        parametro.ParameterName = "@id";
        parametro.Value = intento;
        comando.Parameters.Add(parametro);
        if (await comando.ExecuteScalarAsync() is null) throw new HarnessFailure("fixture intent to lock does not exist");
    }

    private static Pago NuevoPago(string id, string intento, EstadoPago estado, decimal? importePagado = null)
    {
        var ahora = Truncar(DateTime.UtcNow);
        return new Pago
        {
            Id = id, IntentoId = intento, ImporteEsperado = 100m,
            ImportePagado = importePagado ?? (estado is EstadoPago.Aprobado or EstadoPago.DevolucionPendiente or EstadoPago.Devuelto ? 100m : 0m),
            Moneda = "UYU", Estado = estado, ClaveCreacion = Guid.NewGuid(), CreadoUtc = ahora, ActualizadoUtc = ahora
        };
    }

    // Inserta un pago (y, si se pide, la compra que lo confirma) directamente: el estado de partida no depende de Mercado Pago.
    private static async Task SembrarPagoAsync(DisponibilidadFixture f, string intento, EstadoPago estado, bool conCompra, decimal? importePagado = null)
    {
        await using var contexto = DisponibilidadFixture.Crear(f.Conexion);
        await using var tx = await contexto.Database.BeginTransactionAsync();
        await InsertarPagoYCompraAsync(contexto, intento, estado, conCompra, importePagado);
        await tx.CommitAsync();
    }

    // Dentro de la transacción del llamador (con o sin lock sobre intento_compra).
    private static async Task InsertarPagoYCompraAsync(BerrutiDbContext contexto, string intento, EstadoPago estado, bool conCompra, decimal? importePagado)
    {
        var contadores = new ContadoresRepository(contexto, new Correlativo());
        var pago = NuevoPago(await contadores.IncrementarAsync("PG-"), intento, estado, importePagado);
        contexto.Set<Pago>().Add(pago);
        await contexto.SaveChangesAsync();
        if (conCompra)
        {
            contexto.Set<Compra>().Add(new Compra
            {
                Id = await contadores.IncrementarAsync("CO-"), IntentoId = intento, PagoId = pago.Id,
                ImporteTotal = pago.ImporteEsperado, ConfirmadoUtc = Truncar(DateTime.UtcNow)
            });
            await contexto.SaveChangesAsync();
        }
    }

    private static async Task<EstadoGuardado> LeerAsync(DisponibilidadFixture f, string intento)
    {
        await using var contexto = DisponibilidadFixture.Crear(f.Conexion);
        var fila = await contexto.IntentosCompra.AsNoTracking().Where(i => i.Id == intento)
            .Select(i => new { i.CreadoUtc, i.HoldVenceUtc }).SingleAsync();
        var pagos = (await contexto.Set<Pago>().AsNoTracking().Where(p => p.IntentoId == intento).OrderBy(p => p.Id).ToListAsync())
            .Select(p => $"{p.Id}|{p.Estado}|{p.ImportePagado}|{p.ActualizadoUtc.Ticks}").ToList();
        var compra = await contexto.Set<Compra>().AsNoTracking().AnyAsync(c => c.IntentoId == intento);
        return new EstadoGuardado(fila.CreadoUtc, fila.HoldVenceUtc, pagos, compra);
    }

    private static async Task<(int Pagos, DateTime Hold)> LeerPagosYHoldAsync(string conexion, string intento)
    {
        await using var contexto = DisponibilidadFixture.Crear(conexion);
        return (await contexto.Set<Pago>().AsNoTracking().CountAsync(p => p.IntentoId == intento),
            await contexto.IntentosCompra.AsNoTracking().Where(i => i.Id == intento).Select(i => i.HoldVenceUtc).SingleAsync());
    }

    // Intento y cotización reales sobre los dos servicios del fixture externo (igual que PrepararPagoAsync de Program.cs, sin reservar).
    private static async Task<CotizacionPrueba> CotizarAsync(PurchaseFixture compra)
    {
        await using var contexto = DisponibilidadFixture.Crear(compra.ConnectionString);
        var intentos = new IntentosCompraRepository(contexto, new ContadoresRepository(contexto, new Correlativo()),
            new ParametrosCompra { HoldMinutos = 15 }, TimeProvider.System);
        var itinerarios = new ItinerariosService(new BusquedaItinerariosRepository(contexto), TimeProvider.System,
            new API_Berruti.Services.Location.ParametrosUbicacion { ZonaHoraria = TimeZoneInfo.FindSystemTimeZoneById("America/Montevideo") });
        var servicioIntentos = new IntentosCompraService(intentos, itinerarios, TimeProvider.System,
            new API_Berruti.Services.Location.ParametrosUbicacion { ZonaHoraria = TimeZoneInfo.FindSystemTimeZoneById("America/Montevideo") });
        var intento = (await servicioIntentos.CrearAsync(compra.Pasajero, new API_Berruti.DTOs.Operational.IniciarIntentoCompraRequestDto
        {
            Tramos =
            [
                new API_Berruti.DTOs.Operational.SeleccionTramoCompraDto { Orden = 1, ServicioId = compra.ServicioSinAsiento },
                new API_Berruti.DTOs.Operational.SeleccionTramoCompraDto { Orden = 2, ServicioId = compra.ServicioAsignado }
            ]
        })).Intento;
        var cotizacion = await new CotizacionesCompraService(servicioIntentos, itinerarios, TimeProvider.System,
            new API_Berruti.Services.Location.ParametrosUbicacion { ZonaHoraria = TimeZoneInfo.FindSystemTimeZoneById("America/Montevideo") })
            .CotizarAsync(compra.Pasajero, intento.IntentoId);
        return new CotizacionPrueba(intento.IntentoId, cotizacion);
    }

    private static async Task<RegistroPago> ReservarAsync(string conexion, string pasajero, CotizacionPrueba cotizacion)
    {
        await using var contexto = DisponibilidadFixture.Crear(conexion);
        var contadores = new ContadoresRepository(contexto, new Correlativo());
        var intentos = new IntentosCompraRepository(contexto, contadores, new ParametrosCompra { HoldMinutos = 15 }, TimeProvider.System);
        return await new PagosRepository(contexto, intentos, contadores, new Correlativo(), TimeProvider.System,
            new API_Berruti.Services.Location.ParametrosUbicacion { ZonaHoraria = TimeZoneInfo.FindSystemTimeZoneById("America/Montevideo") })
            .ReservarAsync(pasajero, cotizacion.Cotizacion, cotizacion.Cotizacion.HuellaCotizacion);
    }

    private static DateTime Truncar(DateTime utc) => DateTime.SpecifyKind(new DateTime(utc.Ticks - utc.Ticks % 10, DateTimeKind.Utc), DateTimeKind.Utc);

    // Solo el tipo: nunca mensajes de excepción con datos o credenciales.
    private static string Nombre(Exception? error) => error?.GetType().Name ?? "no error";

    private static void Verificar(bool condicion, string afirmacion)
    {
        if (!condicion) throw new HarnessFailure(afirmacion);
        Console.WriteLine($"PASS: {afirmacion}");
    }

    private sealed record CotizacionPrueba(string IntentoId, API_Berruti.DTOs.Operational.CotizarCompraResponseDto Cotizacion);

    private sealed record EstadoGuardado(DateTime CreadoUtc, DateTime HoldVenceUtc, List<string> Pagos, bool TieneCompra)
    {
        public bool Equals(EstadoGuardado? otro) =>
            otro is not null && CreadoUtc == otro.CreadoUtc && HoldVenceUtc == otro.HoldVenceUtc &&
            TieneCompra == otro.TieneCompra && Pagos.SequenceEqual(otro.Pagos);

        public override int GetHashCode() => HashCode.Combine(CreadoUtc, HoldVenceUtc, TieneCompra, Pagos.Count);
    }
}
