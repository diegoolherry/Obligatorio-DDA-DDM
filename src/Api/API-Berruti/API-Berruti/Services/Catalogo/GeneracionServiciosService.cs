using API_Berruti.Data.Catalogo;
using API_Berruti.DTOs.Catalogo;
using API_Berruti.Models.Catalogo;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Catalogo;
using API_Berruti.Services.Vehiculos;

namespace API_Berruti.Services.Catalogo;

// Genera desde el catálogo (FIN-001, FIN-017 T4), por cada día del rango y cada salida del catálogo que corre ese día:
// - una Salida fechada (SA-) con el vehículo de la ruta, una ParadaSalida por cada parada de la ruta (también las sin hora,
//   para que los órdenes sean estables) y sus AsientoSalida según el plano del vehículo;
// - un Servicio por cada par de paradas (i < j) con hora publicada en ambas, de esa misma salida (orden de embarque < desembarque),
//   con la capacidad del vehículo y asiento asignado automáticamente. Las paradas sin hora no generan servicios.
// FIN-017 S5: crea para cada tramo con servicios una tarifa estimada (TarifasEstimadas) vigente desde la fecha desde hasta el
// 31/12 del último año con calendario; no pisa ni se superpone a una tarifa no estimada, y repetir solo cubre los días sin tarifa.
// FIN-017 S6: informa en RutasSinHorasCompletas las rutas con una salida sin hora en alguna parada (no se estimaron por falta de referencia).
// Repetir la generación no duplica: se omiten las salidas por (salida del catálogo, fecha) y los servicios por (salida del
// catálogo, tramo, hora) ya generados; un servicio faltante de una salida existente se agrega a esa misma salida.
// Todo se guarda en una transacción: ante una ruta sin vehículo o un fallo no queda una generación a medias.
public class GeneracionServiciosService(ICatalogoRepository catalogo, IGeneracionServiciosRepository repository) : IGeneracionServiciosService
{
    // Un año de calendario: acota el trabajo y el tamaño de la transacción de una sola solicitud.
    public const int DiasMaximos = 366;

    public async Task<ResultadoGeneracionDto> GenerarAsync(GenerarServiciosDto dto, string? actorIdentificadorPublico = null, DateTime fechaUtc = default)
    {
        if (dto.Desde is null || dto.Hasta is null) throw new ArgumentException("Las fechas desde y hasta son obligatorias.");
        if (dto.Hasta < dto.Desde) throw new ArgumentException("La fecha hasta no puede ser anterior a la fecha desde.");
        var desde = dto.Desde.Value;
        var hasta = dto.Hasta.Value;
        if (hasta.DayNumber - desde.DayNumber + 1 > DiasMaximos)
            throw new ArgumentException($"El rango no puede superar {DiasMaximos} días.");
        if (dto.Capacidad is not null)
            throw new ArgumentException("La capacidad no se informa: la define el vehículo de cada ruta.");
        if (dto.PoliticaAsiento is not null && dto.PoliticaAsiento != PoliticaAsiento.AsignacionAutomatica)
            throw new ArgumentException("Los servicios generados asignan asiento automáticamente; no se admite otra política.");

        var datos = CatalogoActivo.Filtrar(await catalogo.ObtenerAsync());
        // Último año con calendario de feriados cargado: sin él no se sabe qué horario corre (ver CalendarioCatalogo).
        if (datos.Feriados.Count == 0)
            throw new ArgumentException("No hay calendario de feriados cargado: no se puede generar.");
        var ultimoAnio = datos.Feriados.Max(f => f.Fecha.Year);
        if (hasta.Year > ultimoAnio)
            throw new ArgumentException($"La fecha hasta no puede superar el 31/12/{ultimoAnio}, último año con calendario cargado.");

        var vehiculos = (await repository.ListarVehiculosAsync()).ToDictionary(v => v.Id);
        var tramos = (await repository.ListarTramosAsync())
            .GroupBy(t => (t.OrigenId, t.DestinoId))
            .ToDictionary(g => g.Key, g => g.OrderBy(t => t.Id, StringComparer.Ordinal).First());
        var inicio = desde.ToDateTime(TimeOnly.MinValue);
        var fin = hasta.ToDateTime(TimeOnly.MinValue).AddDays(1);
        var existentes = (await repository.ListarGeneradosAsync(inicio, fin))
            .Select(s => (s.SalidaCatalogoId!, s.TramoId, s.Salida)).ToHashSet();
        var salidasExistentes = (await repository.ListarSalidasGeneradasAsync(desde, hasta))
            .ToDictionary(s => (s.SalidaCatalogoId!, s.Fecha));

        var paradasPorRuta = datos.ParadasRuta.GroupBy(p => p.RutaId).ToDictionary(g => g.Key, g => g.OrderBy(p => p.Orden).ToList());
        var salidasPorRuta = datos.Salidas.ToLookup(s => s.RutaId);
        var horasPorSalida = datos.Horas.GroupBy(h => h.SalidaId).ToDictionary(g => g.Key, g => g.OrderBy(h => h.Orden).ToList());
        var rutasPorBloque = datos.Rutas.ToLookup(r => r.BloqueId);
        // FIN-017 T11: salidas del catálogo que son el mismo ómnibus que otra (SalidasCompartidas): no generan Salida propia.
        var absorbidas = SalidasCompartidas.Resolver(datos.Rutas, datos.Salidas, datos.Horas);
        var rutaDeSalida = datos.Salidas.ToDictionary(s => s.Id, s => datos.Rutas.Single(r => r.Id == s.RutaId));
        var bloqueDeRuta = datos.Bloques.ToDictionary(b => b.Id);

        bool PortadoraOpera(string portadoraId, DateOnly fecha)
        {
            var ruta = rutaDeSalida[portadoraId];
            var resolucion = CalendarioCatalogo.Resolver(fecha, bloqueDeRuta[ruta.BloqueId], datos.Feriados, datos.Excepciones);
            return resolucion.Estado == EstadoDia.Opera && resolucion.Dias.Contains(datos.Salidas.Single(x => x.Id == portadoraId).Dias);
        }

        var tramosUsados = new Dictionary<string, Tramo>();
        var tramosNuevos = new List<Tramo>();
        var salidasNuevas = new List<PlanSalida>();
        var serviciosEnExistentes = new List<Servicio>();
        var serviciosCreados = 0;
        var repetidos = 0;
        var salidasRepetidas = 0;
        for (var fecha = desde; fecha <= hasta; fecha = fecha.AddDays(1))
        {
            var dia = fecha.ToDateTime(TimeOnly.MinValue);
            foreach (var bloque in datos.Bloques)
            {
                var resolucion = CalendarioCatalogo.Resolver(fecha, bloque, datos.Feriados, datos.Excepciones);
                if (resolucion.Estado != EstadoDia.Opera) continue;
                foreach (var ruta in rutasPorBloque[bloque.Id])
                {
                    var salidasDelDia = salidasPorRuta[ruta.Id].Where(s => resolucion.Dias.Contains(s.Dias)).ToList();
                    if (salidasDelDia.Count == 0) continue;
                    var paradasRuta = paradasPorRuta.GetValueOrDefault(ruta.Id) ?? [];
                    var paradas = paradasRuta.ToDictionary(p => p.Orden, p => p.ParadaId);
                    var vehiculo = VehiculoDe(ruta, vehiculos);
                    foreach (var salida in salidasDelDia)
                    {
                        // Si la salida que porta el ómnibus también corre ese día, ella ya genera los pares de esta; si no corre, se genera la propia.
                        if (absorbidas.TryGetValue(salida.Id, out var portadoraId) && PortadoraOpera(portadoraId, fecha)) continue;
                        // Una salida existente conserva su identificador; una nueva se planifica sin él hasta guardar.
                        PlanSalida? plan = null;
                        var existente = salidasExistentes.GetValueOrDefault((salida.Id, fecha));
                        var salidaId = existente?.Id;
                        // FIN-049: una salida ya generada conserva su vehículo aunque la ruta haya cambiado el suyo.
                        var capacidad = existente?.VehiculoId is { } propio && vehiculos.TryGetValue(propio, out var suyo)
                            ? suyo.CantidadAsientos : vehiculo.CantidadAsientos;
                        if (salidaId is not null) salidasRepetidas++;
                        else plan = PlanificarSalida(salida.Id, fecha, paradasRuta, vehiculo);

                        var horas = horasPorSalida.GetValueOrDefault(salida.Id) ?? [];
                        for (var i = 0; i < horas.Count; i++)
                        for (var j = i + 1; j < horas.Count; j++)
                        {
                            var clave = (paradas[horas[i].Orden], paradas[horas[j].Orden]);
                            // Una ruta que vuelve a pasar por la misma parada no genera un tramo de la parada a sí misma.
                            if (clave.Item1 == clave.Item2) continue;
                            if (!tramos.TryGetValue(clave, out var tramo))
                            {
                                tramo = new Tramo { OrigenId = clave.Item1, DestinoId = clave.Item2 };
                                tramos[clave] = tramo;
                                tramosNuevos.Add(tramo);
                            }
                            tramosUsados[tramo.Id] = tramo;
                            var horaSalida = dia + horas[i].Hora;
                            if (!existentes.Add((salida.Id, tramo.Id, horaSalida))) { repetidos++; continue; }
                            var servicio = new Servicio
                            {
                                TramoId = tramo.Id, Salida = horaSalida, Llegada = dia + horas[j].Hora,
                                Capacidad = capacidad, PoliticaAsiento = PoliticaAsiento.AsignacionAutomatica,
                                SalidaCatalogoId = salida.Id, SalidaId = salidaId,
                                OrdenEmbarque = horas[i].Orden, OrdenDesembarque = horas[j].Orden
                            };
                            if (plan is null) serviciosEnExistentes.Add(servicio); else plan.Servicios.Add(servicio);
                            serviciosCreados++;
                        }
                        if (plan is not null) salidasNuevas.Add(plan);
                    }
                }
            }
        }

        // Los minutos de cada tramo salen de todo el catálogo activo (no del rango), para que el precio no dependa de qué días se generan.
        var minutosPorTramo = new Dictionary<(string, string), List<int>>();
        foreach (var salida in datos.Salidas)
        {
            // Una salida absorbida es el mismo viaje que su portadora: no aporta una segunda duración (estimada) a los tramos compartidos.
            if (absorbidas.ContainsKey(salida.Id)) continue;
            var paradasSalida = paradasPorRuta.GetValueOrDefault(salida.RutaId)?.ToDictionary(p => p.Orden, p => p.ParadaId);
            var horasSalida = horasPorSalida.GetValueOrDefault(salida.Id);
            if (paradasSalida is null || horasSalida is null) continue;
            for (var i = 0; i < horasSalida.Count; i++)
            for (var j = i + 1; j < horasSalida.Count; j++)
            {
                var clave = (paradasSalida[horasSalida[i].Orden], paradasSalida[horasSalida[j].Orden]);
                if (clave.Item1 == clave.Item2) continue;
                if (!minutosPorTramo.TryGetValue(clave, out var lista)) minutosPorTramo[clave] = lista = [];
                lista.Add((int)(horasSalida[j].Hora - horasSalida[i].Hora).TotalMinutes);
            }
        }
        var (tarifasNuevas, tarifasConservadas) = TarifasEstimadas.Planificar(
            tramosUsados.Values, minutosPorTramo, await repository.ListarTarifasAsync(), inicio, new DateTime(ultimoAnio, 12, 31));
        var rutasIncompletas = datos.Rutas
            .Where(r => salidasPorRuta[r.Id].Any(s => (horasPorSalida.GetValueOrDefault(s.Id)?.Count ?? 0) < (paradasPorRuta.GetValueOrDefault(r.Id)?.Count ?? 0)))
            .Select(r => r.Clave).Order(StringComparer.Ordinal).ToList();

        if (tramosNuevos.Count > 0 || tarifasNuevas.Count > 0 || salidasNuevas.Count > 0 || serviciosEnExistentes.Count > 0)
            await repository.GuardarAsync(tramosNuevos, tarifasNuevas, salidasNuevas, serviciosEnExistentes, actorIdentificadorPublico, fechaUtc);
        return new ResultadoGeneracionDto
        {
            Desde = desde, Hasta = hasta, ServiciosCreados = serviciosCreados, ServiciosExistentes = repetidos, TramosCreados = tramosNuevos.Count,
            SalidasCreadas = salidasNuevas.Count, SalidasExistentes = salidasRepetidas,
            TarifasCreadas = tarifasNuevas.Count, TarifasConservadas = tarifasConservadas, RutasSinHorasCompletas = rutasIncompletas
        };
    }

    private static Vehiculo VehiculoDe(RutaCatalogo ruta, Dictionary<string, Vehiculo> vehiculos)
    {
        if (string.IsNullOrEmpty(ruta.VehiculoId))
            throw new GeneracionNoPosibleException($"La ruta {ruta.Clave} no tiene vehículo asignado: no se genera su plano de asientos.");
        return vehiculos.TryGetValue(ruta.VehiculoId, out var vehiculo)
            ? vehiculo
            : throw new GeneracionNoPosibleException($"La ruta {ruta.Clave} usa el vehículo {ruta.VehiculoId}, que no existe.");
    }

    private static PlanSalida PlanificarSalida(string salidaCatalogoId, DateOnly fecha, List<ParadaRuta> paradasRuta, Vehiculo vehiculo)
    {
        var plan = new PlanSalida { Salida = new Salida { Fecha = fecha, VehiculoId = vehiculo.Id, SalidaCatalogoId = salidaCatalogoId } };
        plan.Paradas.AddRange(paradasRuta.Select(p => new ParadaSalida { Orden = p.Orden, ParadaId = p.ParadaId }));
        plan.Asientos.AddRange(InventarioSalida.CrearAsientos(plan.Salida, vehiculo));
        return plan;
    }
}
