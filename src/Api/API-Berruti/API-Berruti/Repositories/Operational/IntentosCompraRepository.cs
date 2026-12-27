using System.Data;
using API_Berruti.Data;
using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Authentication;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Services.Identifiers;
using API_Berruti.Services.Operational;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace API_Berruti.Repositories.Operational;

public class IntentosCompraRepository : IIntentosCompraRepository, ISeleccionCompra
{
    private const string PrefijoIntento = "IC-";
    private readonly BerrutiDbContext contexto;
    private readonly IContadoresRepository contadores;
    private readonly ParametrosCompra parametros;
    private readonly TimeProvider reloj;

    public IntentosCompraRepository(
        BerrutiDbContext contexto,
        IContadoresRepository contadores,
        ParametrosCompra parametros,
        TimeProvider reloj)
    {
        this.contexto = contexto;
        this.contadores = contadores;
        this.parametros = parametros;
        this.reloj = reloj;
    }

    public async Task<IReadOnlyList<ServicioCompra>> BuscarServiciosAsync(IReadOnlyCollection<string> servicioIds)
    {
        if (servicioIds.Count == 0) return [];
        var ids = servicioIds.Distinct(StringComparer.Ordinal).ToArray();
        return await (from servicio in contexto.Servicios.AsNoTracking()
                      join tramo in contexto.Tramos.AsNoTracking() on servicio.TramoId equals tramo.Id
                      where ids.Contains(servicio.Id)
                      select new ServicioCompra(servicio, tramo.OrigenId, tramo.DestinoId))
            .ToListAsync();
    }

    public async Task<SalidasBloqueadas> BloquearSalidasAsync(
        ItinerarioDto itinerario, IDbContextTransaction transaccion, CancellationToken cancellationToken)
    {
        var cotizacionPorServicio = itinerario.Tramos.ToDictionary(tramo => tramo.ServicioId, StringComparer.Ordinal);
        var iniciales = await contexto.Servicios.AsNoTracking()
            .Where(servicio => cotizacionPorServicio.Keys.Contains(servicio.Id))
            .Select(servicio => new { servicio.Id, servicio.SalidaId, servicio.PoliticaAsiento })
            .ToListAsync(cancellationToken);
        if (iniciales.Count != itinerario.Tramos.Count)
            throw new InvalidOperationException("El itinerario ofrecido cambió antes de crear el intento.");

        var salidasInicialesPorServicio = iniciales.ToDictionary(
            item => item.Id,
            item => (item.SalidaId, item.PoliticaAsiento),
            StringComparer.Ordinal);
        // Orden de bloqueos de quien toma lugares (compra web, mostrador y confirmación): su fila propia (cuenta del
        // vendedor o intento), salidas por id, servicios sin asientos numerados por id y por último los contadores.
        var salidas = iniciales.Where(item => item.PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica)
            .Select(item => item.SalidaId)
            .Where(id => id is not null)
            .Select(id => id!)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();
        var fechasSalidasBloqueadas = new Dictionary<string, DateOnly>(StringComparer.Ordinal);
        foreach (var salidaId in salidas)
            fechasSalidasBloqueadas.Add(salidaId, await BloquearSalidaAsync(salidaId, transaccion, cancellationToken));
        // FIN-048: sin asientos numerados no hay salida que bloquear; el cupo se serializa sobre la fila del servicio.
        foreach (var servicioId in iniciales.Where(item => item.PoliticaAsiento == PoliticaAsiento.SinAsiento)
                     .Select(item => item.Id).OrderBy(id => id, StringComparer.Ordinal))
            await BloquearServicioAsync(servicioId, transaccion, cancellationToken);
        return new SalidasBloqueadas(salidasInicialesPorServicio, fechasSalidasBloqueadas);
    }

    public async Task<IReadOnlyDictionary<string, ServicioCompra>> ValidarOfertaAsync(
        ItinerarioDto itinerario, SalidasBloqueadas bloqueadas, CancellationToken cancellationToken)
    {
        var salidasInicialesPorServicio = bloqueadas.ServiciosIniciales;
        var fechasSalidasBloqueadas = bloqueadas.Fechas;
        var cotizacionPorServicio = itinerario.Tramos.ToDictionary(tramo => tramo.ServicioId, StringComparer.Ordinal);
        var serviciosActuales = await BuscarServiciosAsync(cotizacionPorServicio.Keys.ToArray());
        if (serviciosActuales.Count != itinerario.Tramos.Count)
            throw new InvalidOperationException("El itinerario ofrecido cambió durante la reserva del intento.");
        var serviciosPorId = serviciosActuales.ToDictionary(item => item.Servicio.Id, StringComparer.Ordinal);
        ValidarSalidasYFechasBloqueadas(salidasInicialesPorServicio, serviciosPorId, fechasSalidasBloqueadas);

        foreach (var cotizado in itinerario.Tramos)
        {
            if (!serviciosPorId.TryGetValue(cotizado.ServicioId, out var actual))
                throw new InvalidOperationException("El servicio cotizado ya no está disponible.");
            ValidarServicioCotizado(cotizado, actual);
            if (actual.Servicio.PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica)
            {
                if (actual.Servicio.SalidaId is null || actual.Servicio.OrdenEmbarque is null || actual.Servicio.OrdenDesembarque is null)
                    throw new AsientoNoDisponibleException("El servicio no tiene una salida y un intervalo de asiento válidos.");
                await ValidarParadasServicioAsync(actual.Servicio, actual.OrigenId, actual.DestinoId, cancellationToken);
            }
        }
        return serviciosPorId;
    }

    public async Task<(List<TramoIntentoCompra> Tramos, List<HoldAsiento> Holds)> AsignarAsientosAsync(
        string intentoId,
        ItinerarioDto itinerario,
        IReadOnlyDictionary<string, ServicioCompra> serviciosPorId,
        IReadOnlyDictionary<int, int> asientosElegidos,
        DateTime ahoraUtc,
        bool aceptaParados,
        CancellationToken cancellationToken)
    {
        var parados = new List<TramoItinerarioDto>();
        var paradosPendientes = new List<(string SalidaId, int Embarque, int Desembarque)>();
        var agregado = new List<TramoIntentoCompra>();
        var holds = new List<HoldAsiento>();
        var asignacionesPendientes = new List<(string SalidaId, int Asiento, int Embarque, int Desembarque)>();
        // Los tramos con asiento elegido se reservan primero para que la asignación automática no se lo quite.
        foreach (var cotizado in itinerario.Tramos.OrderBy(tramo => asientosElegidos.ContainsKey(tramo.Orden) ? 0 : 1).ThenBy(tramo => tramo.Orden))
        {
            if (!serviciosPorId.TryGetValue(cotizado.ServicioId, out var actual))
                throw new InvalidOperationException("El servicio cotizado ya no está disponible.");
            ValidarServicioCotizado(cotizado, actual);

            var servicio = actual.Servicio;
            int? numeroAsiento = null;
            var parado = false;
            int? limite = null;
            if (servicio.PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica)
            {
                if (servicio.SalidaId is null || servicio.OrdenEmbarque is null || servicio.OrdenDesembarque is null)
                    throw new AsientoNoDisponibleException("El servicio no tiene una salida y un intervalo de asiento válidos.");
                await ValidarParadasServicioAsync(servicio, actual.OrigenId, actual.DestinoId, cancellationToken);
                numeroAsiento = await SeleccionarAsientoAsync(
                    intentoId, servicio, asignacionesPendientes, ahoraUtc, asientosElegidos.TryGetValue(cotizado.Orden, out var elegido) ? elegido : null, cancellationToken);
                if (numeroAsiento is not null)
                    asignacionesPendientes.Add((servicio.SalidaId, numeroAsiento.Value, servicio.OrdenEmbarque.Value, servicio.OrdenDesembarque.Value));
                else
                {
                    // Ningún asiento cubre todo el tramo: solo queda ir parado.
                    limite = await LimiteParadoAsync(servicio, paradosPendientes, ahoraUtc, cancellationToken);
                    parado = true;
                    parados.Add(cotizado);
                    paradosPendientes.Add((servicio.SalidaId, servicio.OrdenEmbarque.Value, servicio.OrdenDesembarque.Value));
                }
            }
            else
            {
                limite = servicio.Capacidad;
                if (await OcupacionAsientosCompra.Cupo(contexto, [servicio.Id], ahoraUtc).CountAsync(cancellationToken) >= limite)
                    throw new AsientoNoDisponibleException("No queda lugar en el servicio solicitado.");
            }

            agregado.Add(new TramoIntentoCompra
            {
                IntentoId = intentoId,
                Orden = cotizado.Orden,
                ServicioId = servicio.Id,
                TramoId = servicio.TramoId,
                OrigenId = cotizado.Origen.Id ?? throw new InvalidOperationException("La cotización no contiene el identificador del origen."),
                OrigenNombre = cotizado.Origen.Nombre ?? string.Empty,
                DestinoId = cotizado.Destino.Id ?? throw new InvalidOperationException("La cotización no contiene el identificador del destino."),
                DestinoNombre = cotizado.Destino.Nombre ?? string.Empty,
                Salida = servicio.Salida,
                Llegada = servicio.Llegada,
                Importe = cotizado.Importe,
                PoliticaAsiento = servicio.PoliticaAsiento,
                NumeroAsiento = numeroAsiento,
                SalidaId = numeroAsiento is null && !parado ? null : servicio.SalidaId,
                OrdenEmbarque = numeroAsiento is null && !parado ? null : servicio.OrdenEmbarque,
                OrdenDesembarque = numeroAsiento is null && !parado ? null : servicio.OrdenDesembarque,
                Parado = parado,
                LimiteReservado = limite
            });

            if (numeroAsiento is not null)
                holds.Add(new HoldAsiento
                {
                    IntentoId = intentoId,
                    Orden = cotizado.Orden,
                    SalidaId = servicio.SalidaId!,
                    NumeroAsiento = numeroAsiento.Value,
                    OrdenEmbarque = servicio.OrdenEmbarque!.Value,
                    OrdenDesembarque = servicio.OrdenDesembarque!.Value
                });
        }
        if (parados.Count > 0 && !aceptaParados)
            throw new ParadosSinAceptarException(parados.OrderBy(tramo => tramo.Orden).ToList());
        foreach (var tramo in parados) tramo.Parado = true;
        return (agregado, holds);
    }

    // El máximo del modelo de la salida, si todavía queda un lugar parado en todos los segmentos del tramo.
    private async Task<int> LimiteParadoAsync(
        Servicio servicio,
        IReadOnlyCollection<(string SalidaId, int Embarque, int Desembarque)> pendientes,
        DateTime ahoraUtc,
        CancellationToken cancellationToken)
    {
        var salidaId = servicio.SalidaId!;
        var maximo = (await OcupacionAsientosCompra.MaximosParadosAsync(contexto, [salidaId], cancellationToken)).GetValueOrDefault(salidaId);
        var ocupados = (await OcupacionAsientosCompra.Parados(contexto, [salidaId], ahoraUtc)
                .Select(tramo => new { Embarque = tramo.OrdenEmbarque!.Value, Desembarque = tramo.OrdenDesembarque!.Value })
                .ToListAsync(cancellationToken))
            .Select(tramo => (tramo.Embarque, tramo.Desembarque))
            .Concat(pendientes.Where(p => p.SalidaId == salidaId).Select(p => (p.Embarque, p.Desembarque)))
            .ToList();
        if (DisponibilidadAsientos.PicoParados(ocupados, servicio.OrdenEmbarque!.Value, servicio.OrdenDesembarque!.Value) >= maximo)
            throw new AsientoNoDisponibleException("No hay un asiento disponible para el intervalo solicitado.");
        return maximo;
    }

    public async Task<CreacionIntento> CrearAsync(
        string identificadorPublico,
        ItinerarioDto itinerario,
        SolicitudReserva? solicitud = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(itinerario);
        var asientosElegidos = solicitud?.AsientosPorOrden ?? new Dictionary<int, int>();
        var claveCreacion = solicitud?.ClaveCreacion;
        var aceptaParados = solicitud?.AceptaParados ?? false;
        if (contexto.ChangeTracker.HasChanges())
            throw new InvalidOperationException("El contexto debe estar libre de cambios pendientes.");
        if (itinerario.Tramos.Count == 0)
            throw new ArgumentException("El itinerario debe contener al menos un tramo.", nameof(itinerario));

        await using var transaccion = await contexto.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var agregado = new List<TramoIntentoCompra>();
        var holds = new List<HoldAsiento>();
        IntentoCompra? intento = null;
        string? pasajeroId = null;
        try
        {
            pasajeroId = await BuscarPasajeroActivoAsync(identificadorPublico, cancellationToken);
            var bloqueadas = await BloquearSalidasAsync(itinerario, transaccion, cancellationToken);

            solicitud?.ExigirSinPartir?.Invoke();

            // Con los locks tomados y antes de reservar asientos o consumir el contador: una clave ya usada
            // devuelve el intento guardado (la transacción de solo lectura se revierte al liberarla).
            if (claveCreacion is { } clave &&
                await BuscarPorClaveAsync(pasajeroId, clave, itinerario, asientosElegidos, aceptaParados, cancellationToken) is { } existente)
                return existente;

            var serviciosPorId = await ValidarOfertaAsync(itinerario, bloqueadas, cancellationToken);

            var ahoraUtc = TruncarMicrosegundos(reloj.GetUtcNow().UtcDateTime);
            intento = new IntentoCompra
            {
                UsuarioId = pasajeroId,
                ClaveCreacion = claveCreacion,
                AceptaParados = aceptaParados,
                CreadoUtc = ahoraUtc,
                HoldVenceUtc = TruncarMicrosegundos(ahoraUtc.AddMinutes(parametros.HoldMinutos))
            };
            intento.Id = await contadores.IncrementarAsync(PrefijoIntento);

            (agregado, holds) = await AsignarAsientosAsync(intento.Id, itinerario, serviciosPorId, asientosElegidos, ahoraUtc, aceptaParados, cancellationToken);

            // El contador y los asientos también pueden hacer esperar.
            solicitud?.ExigirSinPartir?.Invoke();
            contexto.IntentosCompra.Add(intento);
            contexto.TramosIntentoCompra.AddRange(agregado);
            contexto.HoldsAsiento.AddRange(holds);
            await contexto.SaveChangesAsync(cancellationToken);
            // La inserción puede esperar las filas padre (usuario, servicio): última comprobación antes de confirmar.
            solicitud?.ExigirSinPartir?.Invoke();
            await transaccion.CommitAsync(cancellationToken);
            return new CreacionIntento(new IniciarIntentoCompraResponseDto
            {
                IntentoId = intento.Id,
                Itinerario = itinerario,
                HoldVenceEn = intento.HoldVenceUtc
            }, Reutilizado: false);
        }
        catch (Exception falla)
        {
            try
            {
                await transaccion.RollbackAsync(cancellationToken);
            }
            finally
            {
                foreach (var hold in holds) contexto.Entry(hold).State = EntityState.Detached;
                foreach (var tramo in agregado) contexto.Entry(tramo).State = EntityState.Detached;
                if (intento is not null) contexto.Entry(intento).State = EntityState.Detached;
            }

            // Un duplicado concurrente con la misma clave falla en el índice único: tras revertir se resuelve al intento guardado.
            if (falla is DbUpdateException && claveCreacion is { } claveDuplicada && pasajeroId is not null &&
                await BuscarPorClaveAsync(pasajeroId, claveDuplicada, itinerario, asientosElegidos, aceptaParados, cancellationToken) is { } guardado)
                return guardado;
            throw;
        }
    }

    public async Task<IniciarIntentoCompraResponseDto> ConsultarAsync(
        string identificadorPublico,
        string intentoId,
        CancellationToken cancellationToken = default)
    {
        var pasajeroId = await BuscarPasajeroActivoAsync(identificadorPublico, cancellationToken);
        var intento = await contexto.IntentosCompra.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == intentoId && item.UsuarioId == pasajeroId, cancellationToken)
            ?? throw new KeyNotFoundException("El intento de compra no existe.");
        return await LeerRespuestaAsync(intento, cancellationToken);
    }

    private async Task<IniciarIntentoCompraResponseDto> LeerRespuestaAsync(IntentoCompra intento, CancellationToken cancellationToken)
    {
        var selecciones = await LeerSeleccionesAsync(intento.Id, cancellationToken);
        var itinerario = ReconstruirItinerario(selecciones);
        await MarcarEstimacionesAsync(itinerario, selecciones, cancellationToken);
        return new IniciarIntentoCompraResponseDto
        {
            IntentoId = intento.Id,
            HoldVenceEn = intento.HoldVenceUtc,
            Itinerario = itinerario
        };
    }

    private Task<List<TramoIntentoCompra>> LeerSeleccionesAsync(string intentoId, CancellationToken cancellationToken) =>
        contexto.TramosIntentoCompra.AsNoTracking()
            .Where(tramo => tramo.IntentoId == intentoId)
            .OrderBy(tramo => tramo.Orden)
            .ToListAsync(cancellationToken);

    // Devuelve el intento del pasajero con esa clave (o null). Con otra selección, la clave no se puede reutilizar.
    private async Task<CreacionIntento?> BuscarPorClaveAsync(
        string pasajeroId,
        Guid clave,
        ItinerarioDto itinerario,
        IReadOnlyDictionary<int, int> asientosElegidos,
        bool aceptaParados,
        CancellationToken cancellationToken)
    {
        var existente = await contexto.IntentosCompra.AsNoTracking()
            .SingleOrDefaultAsync(item => item.UsuarioId == pasajeroId && item.ClaveCreacion == clave, cancellationToken);
        if (existente is null) return null;
        var selecciones = await LeerSeleccionesAsync(existente.Id, cancellationToken);
        if (existente.AceptaParados != aceptaParados || !MismaSeleccion(selecciones, itinerario, asientosElegidos))
            throw new ClaveCreacionReutilizadaException();
        var guardado = ReconstruirItinerario(selecciones);
        await MarcarEstimacionesAsync(guardado, selecciones, cancellationToken);
        return new CreacionIntento(new IniciarIntentoCompraResponseDto
        {
            IntentoId = existente.Id,
            HoldVenceEn = existente.HoldVenceUtc,
            Itinerario = guardado
        }, Reutilizado: true);
    }

    // Mismos servicios en el mismo orden y, donde el cliente eligió asiento, el mismo asiento guardado.
    internal static bool MismaSeleccion(
        IReadOnlyList<TramoIntentoCompra> guardados,
        ItinerarioDto itinerario,
        IReadOnlyDictionary<int, int> asientosElegidos)
    {
        var pedidos = itinerario.Tramos.OrderBy(tramo => tramo.Orden).ToList();
        if (guardados.Count != pedidos.Count) return false;
        for (var indice = 0; indice < pedidos.Count; indice++)
        {
            if (!string.Equals(guardados[indice].ServicioId, pedidos[indice].ServicioId, StringComparison.Ordinal)) return false;
            if (asientosElegidos.TryGetValue(pedidos[indice].Orden, out var elegido) && guardados[indice].NumeroAsiento != elegido) return false;
        }
        return true;
    }

    // FIN-017: el intento no guarda si el precio o las horas son estimados; se derivan de la tarifa y la HoraSalida actuales.
    private async Task MarcarEstimacionesAsync(ItinerarioDto itinerario, IReadOnlyList<TramoIntentoCompra> selecciones, CancellationToken cancellationToken)
    {
        var servicioIds = selecciones.Select(t => t.ServicioId).Distinct().ToList();
        var servicios = await contexto.Servicios.AsNoTracking().Where(s => servicioIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, cancellationToken);
        var catalogoIds = servicios.Values.Select(s => s.SalidaCatalogoId).OfType<string>().Distinct().ToList();
        var horas = await contexto.HorasSalida.AsNoTracking().Where(h => h.Estimada && catalogoIds.Contains(h.SalidaId))
            .Select(h => new { h.SalidaId, h.Orden }).ToListAsync(cancellationToken);
        var tramoIds = selecciones.Select(t => t.TramoId).Distinct().ToList();
        var tarifas = await contexto.Tarifas.AsNoTracking().Where(t => t.Estimada && tramoIds.Contains(t.TramoId)).ToListAsync(cancellationToken);
        MarcasEstimacion.Aplicar(itinerario, servicios, horas.Select(h => (h.SalidaId, h.Orden)).ToHashSet(), tarifas);
    }

    private async Task<string> BuscarPasajeroActivoAsync(string identificadorPublico, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(identificadorPublico))
            throw new ArgumentException("La identidad pública del pasajero es obligatoria.", nameof(identificadorPublico));
        var usuario = await (from cuenta in contexto.Usuarios.AsNoTracking()
                             join membresia in contexto.UsuariosRoles.AsNoTracking() on cuenta.Identificador equals membresia.UsuarioId
                             join rol in contexto.Roles.AsNoTracking() on membresia.RolId equals rol.Identificador
                             where cuenta.IdentificadorPublico == identificadorPublico && cuenta.Activo && rol.Nombre == "Pasajero"
                             select cuenta.Identificador)
            .SingleOrDefaultAsync(cancellationToken);
        return usuario ?? throw new UnauthorizedAccessException("La identidad no corresponde a un pasajero activo.");
    }

    private async Task<DateOnly> BloquearSalidaAsync(string salidaId, IDbContextTransaction transaccion, CancellationToken cancellationToken)
    {
        await using var comando = contexto.Database.GetDbConnection().CreateCommand();
        comando.Transaction = transaccion.GetDbTransaction();
        comando.CommandText = "SELECT fecha FROM salida WHERE salida_id = @salidaId FOR UPDATE";
        var parametro = comando.CreateParameter();
        parametro.ParameterName = "@salidaId";
        parametro.Value = salidaId;
        comando.Parameters.Add(parametro);
        var resultado = await comando.ExecuteScalarAsync(cancellationToken);
        if (resultado is null || resultado == DBNull.Value)
            throw new AsientoNoDisponibleException("La salida seleccionada ya no existe.");
        return resultado switch
        {
            DateTime fecha => DateOnly.FromDateTime(fecha),
            DateOnly fecha => fecha,
            _ => throw new InvalidOperationException("La fecha de salida tiene un tipo inesperado.")
        };
    }

    private async Task BloquearServicioAsync(string servicioId, IDbContextTransaction transaccion, CancellationToken cancellationToken)
    {
        await using var comando = contexto.Database.GetDbConnection().CreateCommand();
        comando.Transaction = transaccion.GetDbTransaction();
        comando.CommandText = "SELECT servicio_id FROM servicio WHERE servicio_id = @servicioId FOR UPDATE";
        var parametro = comando.CreateParameter();
        parametro.ParameterName = "@servicioId";
        parametro.Value = servicioId;
        comando.Parameters.Add(parametro);
        // Si el servicio ya no existe, lo informa la revalidación de la oferta.
        await comando.ExecuteScalarAsync(cancellationToken);
    }

    internal static void ValidarSalidasYFechasBloqueadas(
        IReadOnlyDictionary<string, (string? SalidaId, PoliticaAsiento Politica)> salidasInicialesPorServicio,
        IReadOnlyDictionary<string, ServicioCompra> serviciosActuales,
        IReadOnlyDictionary<string, DateOnly> fechasSalidasBloqueadas)
    {
        foreach (var (servicioId, inicial) in salidasInicialesPorServicio)
        {
            if (!serviciosActuales.TryGetValue(servicioId, out var actual))
                throw new InvalidOperationException("El servicio desapareció al revalidar el itinerario.");
            var servicio = actual.Servicio;
            if (servicio.PoliticaAsiento != inicial.Politica)
                throw new InvalidOperationException("La política de asiento cambió durante la creación del intento.");
            if (inicial.Politica != PoliticaAsiento.AsignacionAutomatica) continue;
            if (string.IsNullOrWhiteSpace(inicial.SalidaId) || string.IsNullOrWhiteSpace(servicio.SalidaId))
                throw new AsientoNoDisponibleException("El servicio asignado no tiene una salida estable.");
            if (!string.Equals(servicio.SalidaId, inicial.SalidaId, StringComparison.Ordinal))
                throw new InvalidOperationException("La salida del servicio cambió después de adquirir sus locks.");
            if (!fechasSalidasBloqueadas.TryGetValue(inicial.SalidaId, out var fechaBloqueada))
                throw new AsientoNoDisponibleException("No se adquirió el lock de la salida asignada al servicio.");
            if (DateOnly.FromDateTime(servicio.Salida) != fechaBloqueada)
                throw new AsientoNoDisponibleException("La fecha local del servicio no coincide con la fecha de su salida.");
        }

        foreach (var (servicioId, actual) in serviciosActuales)
            if (!salidasInicialesPorServicio.ContainsKey(servicioId) && actual.Servicio.PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica)
                throw new InvalidOperationException("Se encontró un servicio asignado fuera del conjunto inicial bloqueado.");
    }

    private async Task ValidarParadasServicioAsync(Servicio servicio, string origenId, string destinoId, CancellationToken cancellationToken)
    {
        var origen = await contexto.ParadasSalida.AsNoTracking().SingleOrDefaultAsync(
            parada => parada.SalidaId == servicio.SalidaId && parada.Orden == servicio.OrdenEmbarque, cancellationToken);
        var destino = await contexto.ParadasSalida.AsNoTracking().SingleOrDefaultAsync(
            parada => parada.SalidaId == servicio.SalidaId && parada.Orden == servicio.OrdenDesembarque, cancellationToken);
        if (origen is null || destino is null || origen.ParadaId != origenId || destino.ParadaId != destinoId ||
            servicio.OrdenEmbarque >= servicio.OrdenDesembarque)
            throw new AsientoNoDisponibleException("El servicio no coincide con las ocurrencias ordenadas de su salida.");
    }

    // Nulo si ningún asiento está libre en todo el intervalo; un asiento pedido y no libre se rechaza, nunca se reemplaza.
    private async Task<int?> SeleccionarAsientoAsync(
        string intentoId,
        Servicio servicio,
        IReadOnlyCollection<(string SalidaId, int Asiento, int Embarque, int Desembarque)> asignacionesPendientes,
        DateTime ahoraUtc,
        int? asientoElegido,
        CancellationToken cancellationToken)
    {
        var salidaId = servicio.SalidaId!;
        var embarque = servicio.OrdenEmbarque!.Value;
        var desembarque = servicio.OrdenDesembarque!.Value;
        var inventario = await contexto.AsientosSalida.AsNoTracking()
            .Where(asiento => asiento.SalidaId == salidaId)
            .OrderBy(asiento => asiento.NumeroAsiento)
            .Select(asiento => asiento.NumeroAsiento)
            .ToListAsync(cancellationToken);
        var activos = await (from hold in contexto.HoldsAsiento.AsNoTracking()
                             join intento in contexto.IntentosCompra.AsNoTracking() on hold.IntentoId equals intento.Id
                             where hold.SalidaId == salidaId && intento.HoldVenceUtc > ahoraUtc &&
                                   hold.OrdenEmbarque < desembarque && embarque < hold.OrdenDesembarque
                             select new { hold.NumeroAsiento, hold.OrdenEmbarque, hold.OrdenDesembarque })
            .ToListAsync(cancellationToken);
        var candidato = new TramoIntentoCompra
        {
            IntentoId = intentoId,
            SalidaId = salidaId,
            PoliticaAsiento = PoliticaAsiento.AsignacionAutomatica,
            OrdenEmbarque = embarque,
            OrdenDesembarque = desembarque
        };
        var asientosConfirmados = await OcupacionAsientosCompra.TicketsConfirmados(
                contexto.Set<Ticket>().AsNoTracking(),
                contexto.Set<CompraServicio>().AsNoTracking(),
                contexto.TramosIntentoCompra.AsNoTracking())
            .Where(OcupacionAsientosCompra.IntervalosSuperpuestos(candidato))
            .Where(tramo => tramo.NumeroAsiento.HasValue)
            .Select(tramo => tramo.NumeroAsiento!.Value)
            .ToListAsync(cancellationToken);

        // Regla única de superposición: la misma que usa la consulta de asientos del servicio.
        var ocupaciones = activos.Select(hold => new OcupacionAsiento(salidaId, hold.NumeroAsiento, hold.OrdenEmbarque, hold.OrdenDesembarque))
            .Concat(asientosConfirmados.Select(numero => new OcupacionAsiento(salidaId, numero, embarque, desembarque)))
            .Concat(asignacionesPendientes.Select(hold => new OcupacionAsiento(hold.SalidaId, hold.Asiento, hold.Embarque, hold.Desembarque)));
        var ocupados = DisponibilidadAsientos.Ocupados(salidaId, ocupaciones, embarque, desembarque);

        if (asientoElegido is { } elegido)
        {
            if (!inventario.Contains(elegido) || ocupados.Contains(elegido))
                throw new AsientoSolicitadoNoDisponibleException(elegido);
            return elegido;
        }
        return inventario.Where(asiento => !ocupados.Contains(asiento)).Select(asiento => (int?)asiento).FirstOrDefault();
    }

    private static void ValidarServicioCotizado(TramoItinerarioDto cotizado, ServicioCompra actual)
    {
        var servicio = actual.Servicio;
        if (servicio.Id != cotizado.ServicioId || servicio.TramoId != cotizado.TramoId ||
            servicio.Salida != cotizado.Salida || servicio.Llegada != cotizado.Llegada ||
            servicio.PoliticaAsiento != cotizado.PoliticaAsiento ||
            actual.OrigenId != cotizado.Origen.Id || actual.DestinoId != cotizado.Destino.Id)
            throw new InvalidOperationException("El servicio ofrecido cambió antes de guardar el intento.");
        if (cotizado.Importe < 0)
            throw new InvalidOperationException("La cotización ofrecida contiene un importe inválido.");
    }

    private static ItinerarioDto ReconstruirItinerario(IReadOnlyList<TramoIntentoCompra> tramos)
    {
        if (tramos.Count == 0) throw new InvalidOperationException("El intento guardado no contiene tramos.");
        var dto = tramos.Select(tramo => new TramoItinerarioDto
        {
            Orden = tramo.Orden,
            ServicioId = tramo.ServicioId,
            TramoId = tramo.TramoId,
            Origen = new ParadaDto { Id = tramo.OrigenId, Nombre = tramo.OrigenNombre },
            Destino = new ParadaDto { Id = tramo.DestinoId, Nombre = tramo.DestinoNombre },
            Salida = tramo.Salida,
            Llegada = tramo.Llegada,
            Importe = tramo.Importe,
            PoliticaAsiento = tramo.PoliticaAsiento,
            Parado = tramo.Parado
        }).ToList();
        var primero = dto[0];
        var ultimo = dto[^1];
        var transbordo = dto.Count > 1
            ? new TransbordoDto { Parada = primero.Destino, Minutos = (int)(dto[1].Salida - primero.Llegada).TotalMinutes }
            : null;
        return new ItinerarioDto
        {
            Salida = primero.Salida,
            Llegada = ultimo.Llegada,
            PrecioTotal = dto.Sum(tramo => tramo.Importe),
            Transbordo = transbordo,
            Tramos = dto
        };
    }

    private static DateTime TruncarMicrosegundos(DateTime valorUtc) =>
        DateTime.SpecifyKind(new DateTime(valorUtc.Ticks - valorUtc.Ticks % 10, DateTimeKind.Utc), DateTimeKind.Utc);

    internal static bool IntervalsOverlap(int firstBoarding, int firstAlighting, int secondBoarding, int secondAlighting) =>
        firstBoarding < secondAlighting && secondBoarding < firstAlighting;
}
