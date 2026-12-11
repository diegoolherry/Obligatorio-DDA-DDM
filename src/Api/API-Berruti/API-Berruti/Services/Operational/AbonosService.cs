using System.Globalization;
using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Operational;
using API_Berruti.Services.Location;

namespace API_Berruti.Services.Operational;

// MVP-006 T2a. El administrador asigna, renueva, suspende y reactiva conjuntos de abonos; el pasajero consulta los suyos.
// Los itinerarios candidatos salen de la búsqueda de MVP-003 (IItinerariosPeriodoService), sobre los servicios del mes
// elegido, sin repetir su lógica.
// Meses y «hoy» se calculan en la zona horaria académica de la sección "Ubicacion".
public sealed class AbonosService : IAbonosService
{
    public const int UnidadesMinimas = Abono.UnidadesMinimas;
    public const int UnidadesMaximas = Abono.UnidadesMaximas;

    private const string MensajeEscrituraConcurrente = "Hay otro cambio en curso sobre esos abonos. Reintentá en unos segundos.";
    private const string MensajeItinerarioDuplicado = "El pasajero ya tiene abonos de ese itinerario en ese mes. Usá Renovar para reemplazarlos.";

    private readonly IAbonosRepository _repositorio;
    private readonly IItinerariosPeriodoService _itinerarios;
    private readonly TimeProvider _reloj;
    private readonly TimeZoneInfo _zona;

    public AbonosService(IAbonosRepository repositorio, IItinerariosPeriodoService itinerarios, TimeProvider reloj, ParametrosUbicacion parametros)
    {
        _repositorio = repositorio;
        _itinerarios = itinerarios;
        _reloj = reloj;
        _zona = parametros.ZonaHoraria;
    }

    public async Task<IReadOnlyList<OpcionItinerarioAbonoDto>> ListarOpcionesAsync(string? origenId, string? destinoId, string? mes, CancellationToken cancellationToken = default)
    {
        var primerDia = ExigirMesVigenteOFuturo(mes);
        var opciones = new Dictionary<string, OpcionItinerarioAbonoDto>(StringComparer.Ordinal);
        // ArgumentException (paradas faltantes o iguales) y KeyNotFoundException (parada inexistente) suben tal cual.
        // Una sola consulta de servicios para todo el mes; las opciones son los itinerarios de cualquiera de sus días.
        var ultimoDia = primerDia.AddMonths(1).AddDays(-1);
        foreach (var itinerario in await _itinerarios.BuscarEnPeriodoAsync(origenId, destinoId, DateOnly.FromDateTime(primerDia), DateOnly.FromDateTime(ultimoDia)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var clave = string.Join(FabricaAbonos.SeparadorClave, itinerario.Tramos.Select(t => t.TramoId));
            if (opciones.ContainsKey(clave)) continue;
            opciones[clave] = new OpcionItinerarioAbonoDto
            {
                Transbordo = itinerario.Transbordo?.Parada,
                Tramos = itinerario.Tramos.OrderBy(t => t.Orden).Select((t, i) => new TramoAbonoDto
                {
                    Orden = i + 1, TramoId = t.TramoId, Origen = t.Origen, Destino = t.Destino
                }).ToList()
            };
        }
        if (opciones.Count == 0) throw new KeyNotFoundException("No hay itinerarios entre las paradas indicadas en ese mes.");
        return opciones.Values
            .OrderBy(o => o.Tramos.Count)
            .ThenBy(o => string.Join(FabricaAbonos.SeparadorClave, o.Tramos.Select(t => t.TramoId)), StringComparer.Ordinal)
            .ToList();
    }

    public async Task<AsignacionAbonosDto> AsignarAsync(AsignarAbonosRequestDto solicitud, string actorIdentificadorPublico, CancellationToken cancellationToken = default)
    {
        ExigirActorAdministrativo(actorIdentificadorPublico);
        if (solicitud is null) throw new ArgumentException("La solicitud es obligatoria.");
        var correo = ExigirCorreo(solicitud.CorreoPasajero);
        var mes = ExigirMesVigenteOFuturo(solicitud.Mes);
        ExigirUnidades(solicitud.Unidades);
        var tramoIds = solicitud.TramoIds ?? [];
        if (tramoIds.Count == 0 || tramoIds.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("El itinerario elegido es obligatorio.");

        var pasajero = await _repositorio.BuscarPasajeroPorCorreoAsync(correo, cancellationToken)
            ?? throw new KeyNotFoundException("No existe un pasajero activo con ese correo.");

        var opciones = await ListarOpcionesAsync(solicitud.OrigenId, solicitud.DestinoId, solicitud.Mes, cancellationToken);
        var elegida = opciones.FirstOrDefault(o => o.Tramos.Select(t => t.TramoId).SequenceEqual(tramoIds, StringComparer.Ordinal))
            ?? throw new ArgumentException("El itinerario elegido no es una opción entre las paradas indicadas.");
        var pares = elegida.Tramos.Select(t => (ExtremoA: t.Origen.Id!, ExtremoB: t.Destino.Id!)).ToList();

        if (await _repositorio.BuscarVigenteAsync(pasajero.Id, FabricaAbonos.Clave(pares), mes, cancellationToken) is not null)
            throw new AbonoConflictoException(MensajeItinerarioDuplicado);

        var ahoraUtc = _reloj.GetUtcNow().UtcDateTime;
        var (asignacion, abonos) = FabricaAbonos.Construir(pasajero.Id, pares, mes, solicitud.Unidades, 1, ahoraUtc);
        if (!await _repositorio.CrearAsync(asignacion, abonos, actorIdentificadorPublico, pasajero.IdentificadorPublico, ahoraUtc, cancellationToken))
            throw new AbonoConflictoException(MensajeItinerarioDuplicado);
        return await MapearAdministracionAsync(new AsignacionAbonosRegistro(asignacion, pasajero.Correo, pasajero.IdentificadorPublico, abonos), cancellationToken);
    }

    public async Task<AsignacionAbonosDto> RenovarAsync(string asignacionId, RenovarAbonosRequestDto solicitud, string actorIdentificadorPublico, CancellationToken cancellationToken = default)
    {
        ExigirActorAdministrativo(actorIdentificadorPublico);
        if (solicitud is null) throw new ArgumentException("La solicitud es obligatoria.");
        var mes = ExigirMesVigenteOFuturo(solicitud.Mes);
        ExigirUnidades(solicitud.Unidades);
        var actual = await BuscarVigenteORechazarAsync(asignacionId, cancellationToken);
        // L9: un conjunto suspendido no se renueva; el administrador lo reactiva primero.
        if (actual.Asignacion.Suspendida)
            throw new AbonoConflictoException("Ese conjunto de abonos está suspendido. Hay que reactivar el conjunto antes de renovarlo.");

        // Mismo itinerario (los pares de paradas salen del conjunto que se reemplaza), mes y unidades nuevos.
        var pares = actual.Abonos.OrderBy(a => a.Orden).Select(a => (a.ExtremoAId, a.ExtremoBId)).ToList();
        // L12: igual que al asignar, el itinerario tiene que seguir siendo una opción de los servicios del mes elegido.
        // Un mes sin servicios entre las paradas lanza KeyNotFoundException (404), la misma salida que la asignación.
        var opciones = await ListarOpcionesAsync(actual.Asignacion.OrigenId, actual.Asignacion.DestinoId, solicitud.Mes, cancellationToken);
        var clave = FabricaAbonos.Clave(pares);
        if (!opciones.Any(o => FabricaAbonos.Clave(o.Tramos.Select(t => (ExtremoA: t.Origen.Id!, ExtremoB: t.Destino.Id!)).ToList()) == clave))
            throw new ArgumentException("El itinerario elegido no es una opción entre las paradas indicadas.");
        var existente = await _repositorio.BuscarVigenteAsync(actual.Asignacion.PasajeroId, clave, mes, cancellationToken);
        if (existente is not null && existente.Id != actual.Asignacion.Id)
            throw new AbonoConflictoException(MensajeItinerarioDuplicado);

        var ahoraUtc = _reloj.GetUtcNow().UtcDateTime;
        var (nueva, abonos) = FabricaAbonos.Construir(actual.Asignacion.PasajeroId, pares, mes, solicitud.Unidades, actual.Asignacion.Generacion + 1, ahoraUtc);
        ResultadoReemplazo resultado;
        try { resultado = await _repositorio.ReemplazarAsync(actual.Asignacion.Id, nueva, abonos, ahoraUtc,
            actorIdentificadorPublico, actual.IdentificadorPublicoPasajero, cancellationToken); }
        catch (AbonosEscrituraConcurrenteException) { throw new AbonoConflictoException(MensajeEscrituraConcurrente); }
        if (resultado == ResultadoReemplazo.YaReemplazado)
            throw new AbonoConflictoException("Esos abonos ya fueron reemplazados o suspendidos por otra operación. Volvé a consultarlos.");
        if (resultado == ResultadoReemplazo.ItinerarioDuplicado)
            throw new AbonoConflictoException(MensajeItinerarioDuplicado);
        return await MapearAdministracionAsync(new AsignacionAbonosRegistro(nueva, actual.CorreoPasajero,
            actual.IdentificadorPublicoPasajero, abonos), cancellationToken);
    }

    public Task<AsignacionAbonosDto> SuspenderAsync(string asignacionId, string actorIdentificadorPublico, CancellationToken cancellationToken = default) =>
        CambiarSuspensionAsync(asignacionId, true, actorIdentificadorPublico, cancellationToken);

    public Task<AsignacionAbonosDto> ReactivarAsync(string asignacionId, string actorIdentificadorPublico, CancellationToken cancellationToken = default) =>
        CambiarSuspensionAsync(asignacionId, false, actorIdentificadorPublico, cancellationToken);

    public async Task<IReadOnlyList<AsignacionAbonosDto>> ListarDePasajeroAsync(string? correoPasajero, CancellationToken cancellationToken = default)
    {
        var pasajero = await _repositorio.BuscarPasajeroPorCorreoAsync(ExigirCorreo(correoPasajero), cancellationToken)
            ?? throw new KeyNotFoundException("No existe un pasajero activo con ese correo.");
        var registros = await _repositorio.ListarVigentesDePasajeroAsync(pasajero, cancellationToken);
        var resultado = new List<AsignacionAbonosDto>();
        foreach (var registro in registros.OrderByDescending(r => r.Asignacion.VigenteDesde).ThenBy(r => r.Asignacion.ClaveItinerario, StringComparer.Ordinal))
            resultado.Add(await MapearAdministracionAsync(registro, cancellationToken));
        return resultado;
    }

    public async Task<ListaAbonosPasajeroDto> ListarPropiosAsync(string identificadorPublico, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(identificadorPublico))
            throw new UnauthorizedAccessException("La identidad del pasajero es obligatoria.");
        var pasajero = await _repositorio.BuscarPasajeroPorIdentificadorPublicoAsync(identificadorPublico, cancellationToken)
            ?? throw new UnauthorizedAccessException("La identidad no corresponde a un pasajero activo.");
        var registros = (await _repositorio.ListarVigentesDePasajeroAsync(pasajero, cancellationToken))
            .OrderByDescending(r => r.Asignacion.VigenteDesde).ThenBy(r => r.Asignacion.ClaveItinerario, StringComparer.Ordinal).ToList();
        var nombres = await _repositorio.NombresDeParadasAsync(registros.SelectMany(IdsDeParadas), cancellationToken);
        var hoy = HoyLocal();
        return new ListaAbonosPasajeroDto { Conjuntos = registros.Select(r => MapearPasajero(r, nombres, hoy)).ToList() };
    }

    private async Task<AsignacionAbonosDto> CambiarSuspensionAsync(string asignacionId, bool suspendida, string actorIdentificadorPublico, CancellationToken cancellationToken)
    {
        ExigirActorAdministrativo(actorIdentificadorPublico);
        var actual = await BuscarVigenteORechazarAsync(asignacionId, cancellationToken);
        if (actual.Asignacion.Suspendida != suspendida)
        {
            // Sin filas afectadas: una renovación reemplazó el conjunto entre la lectura y la escritura.
            bool escrita;
            try { escrita = await _repositorio.EstablecerSuspensionAsync(actual.Asignacion.Id, suspendida,
                actorIdentificadorPublico, actual.IdentificadorPublicoPasajero, _reloj.GetUtcNow().UtcDateTime, cancellationToken); }
            catch (AbonosEscrituraConcurrenteException) { throw new AbonoConflictoException(MensajeEscrituraConcurrente); }
            if (!escrita)
                throw new AbonoConflictoException("Ese conjunto de abonos fue reemplazado por una renovación y ya no está vigente.");
            actual.Asignacion.Suspendida = suspendida;
        }
        return await MapearAdministracionAsync(actual, cancellationToken);
    }

    // Un conjunto reemplazado ya no existe para el administrador: no se renueva ni se suspende.
    private async Task<AsignacionAbonosRegistro> BuscarVigenteORechazarAsync(string asignacionId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(asignacionId)) throw new ArgumentException("El identificador del conjunto es obligatorio.");
        var registro = await _repositorio.BuscarAsignacionAsync(asignacionId, cancellationToken)
            ?? throw new KeyNotFoundException("No existe ese conjunto de abonos.");
        if (registro.Asignacion.ReemplazadaUtc is not null)
            throw new AbonoConflictoException("Ese conjunto de abonos fue reemplazado por una renovación y ya no está vigente.");
        return registro;
    }

    private static string ExigirCorreo(string? correo)
    {
        if (string.IsNullOrWhiteSpace(correo)) throw new ArgumentException("El correo del pasajero es obligatorio.");
        return correo;
    }

    private static void ExigirActorAdministrativo(string? actorIdentificadorPublico)
    {
        if (string.IsNullOrWhiteSpace(actorIdentificadorPublico))
            throw new UnauthorizedAccessException("La identidad administrativa es obligatoria.");
    }

    // «yyyy-MM»; el mes en curso o uno futuro en hora de Uruguay (L6). Devuelve el primer día del mes.
    private DateTime ExigirMesVigenteOFuturo(string? mes)
    {
        if (!DateTime.TryParseExact(mes, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var primerDia))
            throw new ArgumentException("El mes es obligatorio y debe tener el formato yyyy-MM.");
        var hoy = HoyLocal();
        if (primerDia < new DateTime(hoy.Year, hoy.Month, 1))
            throw new ArgumentException("El mes debe ser el actual o uno futuro.");
        return primerDia;
    }

    private static void ExigirUnidades(int unidades)
    {
        if (unidades is < UnidadesMinimas or > UnidadesMaximas)
            throw new ArgumentException($"Las unidades deben ser un entero entre {UnidadesMinimas} y {UnidadesMaximas}.");
    }

    // Día actual de Uruguay a las 00:00.
    private DateTime HoyLocal() => TimeZoneInfo.ConvertTimeFromUtc(_reloj.GetUtcNow().UtcDateTime, _zona).Date;

    private static IEnumerable<string> IdsDeParadas(AsignacionAbonosRegistro registro) =>
        registro.Abonos.SelectMany(a => new[] { a.ExtremoAId, a.ExtremoBId })
            .Append(registro.Asignacion.OrigenId).Append(registro.Asignacion.DestinoId);

    private static ParadaDto Parada(IReadOnlyDictionary<string, string> nombres, string id) =>
        new() { Id = id, Nombre = nombres.GetValueOrDefault(id, string.Empty) };

    private static string Mes(DateTime primerDia) => primerDia.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    private async Task<AsignacionAbonosDto> MapearAdministracionAsync(AsignacionAbonosRegistro registro, CancellationToken cancellationToken)
    {
        var nombres = await _repositorio.NombresDeParadasAsync(IdsDeParadas(registro), cancellationToken);
        var a = registro.Asignacion;
        var hoy = HoyLocal();
        return new AsignacionAbonosDto
        {
            Id = a.Id,
            CorreoPasajero = registro.CorreoPasajero,
            Origen = Parada(nombres, a.OrigenId),
            Destino = Parada(nombres, a.DestinoId),
            Mes = Mes(a.VigenteDesde),
            VigenteDesde = DateOnly.FromDateTime(a.VigenteDesde),
            VigenteHasta = DateOnly.FromDateTime(a.VigenteHasta),
            Generacion = a.Generacion,
            Suspendida = a.Suspendida,
            Abonos = registro.Abonos.OrderBy(x => x.Orden).Select(x => new AbonoAdministracionDto
            {
                Id = x.Id,
                Orden = x.Orden,
                Origen = Parada(nombres, x.ExtremoAId),
                Destino = Parada(nombres, x.ExtremoBId),
                Iniciales = x.Iniciales,
                Saldo = x.Saldo,
                Estado = EstadosAbono.Calcular(a.Suspendida, a.VigenteHasta, x.Saldo, hoy)
            }).ToList()
        };
    }

    private static ConjuntoAbonosPasajeroDto MapearPasajero(AsignacionAbonosRegistro registro, IReadOnlyDictionary<string, string> nombres, DateTime hoy)
    {
        var a = registro.Asignacion;
        var desde = DateOnly.FromDateTime(a.VigenteDesde);
        var hasta = DateOnly.FromDateTime(a.VigenteHasta);
        return new ConjuntoAbonosPasajeroDto
        {
            AsignacionId = a.Id,
            Origen = Parada(nombres, a.OrigenId),
            Destino = Parada(nombres, a.DestinoId),
            Mes = Mes(a.VigenteDesde),
            VigenteDesde = desde,
            VigenteHasta = hasta,
            Suspendido = a.Suspendida,
            Abonos = registro.Abonos.OrderBy(x => x.Orden).Select(x =>
            {
                var estado = EstadosAbono.Calcular(a.Suspendida, a.VigenteHasta, x.Saldo, hoy);
                var motivo = MotivoQrOculto(estado, a.VigenteDesde, a.VigenteHasta, hoy);
                return new AbonoPasajeroDto
                {
                    Id = x.Id,
                    Orden = x.Orden,
                    Origen = Parada(nombres, x.ExtremoAId),
                    Destino = Parada(nombres, x.ExtremoBId),
                    VigenteDesde = desde,
                    VigenteHasta = hasta,
                    Iniciales = x.Iniciales,
                    Saldo = x.Saldo,
                    Estado = estado,
                    // L5: el QR se oculta salvo que el abono esté activo; un mes futuro todavía no se puede usar.
                    QrOpaco = motivo is null ? x.QrOpaco : null,
                    MotivoQrOculto = motivo
                };
            }).ToList()
        };
    }

    private static string? MotivoQrOculto(EstadoAbono estado, DateTime desde, DateTime hasta, DateTime hoy) => estado switch
    {
        EstadoAbono.Vencido => $"El abono venció el {hasta:yyyy-MM-dd}.",
        EstadoAbono.Suspendido => "El abono está suspendido por la administración.",
        EstadoAbono.Agotado => "El abono no tiene saldo.",
        _ when hoy < desde => $"El abono es válido desde el {desde:yyyy-MM-dd}.",
        _ => null
    };
}
