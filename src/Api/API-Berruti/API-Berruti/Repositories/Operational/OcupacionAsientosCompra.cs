using System.Linq.Expressions;
using API_Berruti.Data;
using API_Berruti.Models.Operational;
using API_Berruti.Services.Operational;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Operational;

public static class OcupacionAsientosCompra
{
    public static IQueryable<TramoIntentoCompra> TicketsConfirmados(
        IQueryable<Ticket> tickets,
        IQueryable<CompraServicio> compraServicios,
        IQueryable<TramoIntentoCompra> seleccion)
    {
        ArgumentNullException.ThrowIfNull(tickets);
        ArgumentNullException.ThrowIfNull(compraServicios);
        ArgumentNullException.ThrowIfNull(seleccion);

        return tickets
            .Join(compraServicios,
                ticket => ticket.CompraServicioId,
                servicio => servicio.Id,
                (_, servicio) => servicio)
            .Join(seleccion,
                servicio => new { servicio.IntentoId, servicio.Orden },
                tramo => new { tramo.IntentoId, tramo.Orden },
                (_, tramo) => tramo);
    }

    private static IQueryable<TramoIntentoCompra> Confirmados(BerrutiDbContext contexto) => TicketsConfirmados(
        contexto.Set<Ticket>().AsNoTracking(), contexto.Set<CompraServicio>().AsNoTracking(), contexto.TramosIntentoCompra.AsNoTracking());

    // FIN-048: lo que ocupa un lugar sin número: un ticket emitido o una reserva web vigente (su propio tramo).
    private static IQueryable<TramoIntentoCompra> ReservadosOConfirmados(BerrutiDbContext contexto, DateTime ahoraUtc)
    {
        var confirmados = Confirmados(contexto);
        return contexto.TramosIntentoCompra.AsNoTracking().Where(tramo =>
            contexto.IntentosCompra.Any(intento => intento.Id == tramo.IntentoId && intento.HoldVenceUtc > ahoraUtc)
            || confirmados.Any(c => c.IntentoId == tramo.IntentoId && c.Orden == tramo.Orden));
    }

    // Lugares parados tomados en esas salidas, por todos sus servicios.
    public static IQueryable<TramoIntentoCompra> Parados(BerrutiDbContext contexto, IReadOnlyCollection<string> salidaIds, DateTime ahoraUtc) =>
        ReservadosOConfirmados(contexto, ahoraUtc).Where(tramo => tramo.Parado && salidaIds.Contains(tramo.SalidaId!));

    public static IQueryable<TramoIntentoCompra> ParadosConfirmados(BerrutiDbContext contexto, string salidaId) =>
        Confirmados(contexto).Where(tramo => tramo.Parado && tramo.SalidaId == salidaId);

    // Cupo tomado en servicios sin asientos numerados (limitados por su capacidad).
    public static IQueryable<TramoIntentoCompra> Cupo(BerrutiDbContext contexto, IReadOnlyCollection<string> servicioIds, DateTime ahoraUtc) =>
        ReservadosOConfirmados(contexto, ahoraUtc)
            .Where(tramo => tramo.PoliticaAsiento == PoliticaAsiento.SinAsiento && servicioIds.Contains(tramo.ServicioId));

    public static IQueryable<TramoIntentoCompra> CupoConfirmado(BerrutiDbContext contexto, string servicioId) =>
        Confirmados(contexto).Where(tramo => tramo.PoliticaAsiento == PoliticaAsiento.SinAsiento && tramo.ServicioId == servicioId);

    // Máximo de parados del modelo asignado a cada salida; una salida sin vehículo no admite parados (no aparece).
    public static async Task<Dictionary<string, int>> MaximosParadosAsync(
        BerrutiDbContext contexto, IReadOnlyCollection<string> salidaIds, CancellationToken cancellationToken) =>
        await (from salida in contexto.Salidas.AsNoTracking()
               join vehiculo in contexto.Vehiculos.AsNoTracking() on salida.VehiculoId equals vehiculo.Id
               where salidaIds.Contains(salida.Id)
               select new { salida.Id, vehiculo.MaximoParados })
            .ToDictionaryAsync(x => x.Id, x => x.MaximoParados, cancellationToken);

    // Asientos ocupados de esas salidas: holds vigentes y tickets confirmados con número.
    public static async Task<List<OcupacionAsiento>> AsientosAsync(
        BerrutiDbContext contexto, IReadOnlyCollection<string> salidaIds, DateTime ahoraUtc, CancellationToken cancellationToken)
    {
        var holds = await (from hold in contexto.HoldsAsiento.AsNoTracking()
                           join intento in contexto.IntentosCompra.AsNoTracking() on hold.IntentoId equals intento.Id
                           where salidaIds.Contains(hold.SalidaId) && intento.HoldVenceUtc > ahoraUtc
                           select new OcupacionAsiento(hold.SalidaId, hold.NumeroAsiento, hold.OrdenEmbarque, hold.OrdenDesembarque))
            .ToListAsync(cancellationToken);
        var vendidos = await Confirmados(contexto)
            .Where(tramo => salidaIds.Contains(tramo.SalidaId!) && tramo.NumeroAsiento.HasValue
                && tramo.OrdenEmbarque.HasValue && tramo.OrdenDesembarque.HasValue)
            .Select(tramo => new OcupacionAsiento(tramo.SalidaId!, tramo.NumeroAsiento!.Value, tramo.OrdenEmbarque!.Value, tramo.OrdenDesembarque!.Value))
            .ToListAsync(cancellationToken);
        holds.AddRange(vendidos);
        return holds;
    }

    public static Expression<Func<TramoIntentoCompra, bool>> Superpuestos(TramoIntentoCompra candidato)
        => CrearPredicado(candidato, compararAsiento: true);

    public static Expression<Func<TramoIntentoCompra, bool>> IntervalosSuperpuestos(TramoIntentoCompra candidato)
        => CrearPredicado(candidato, compararAsiento: false);

    private static Expression<Func<TramoIntentoCompra, bool>> CrearPredicado(
        TramoIntentoCompra candidato,
        bool compararAsiento)
    {
        ArgumentNullException.ThrowIfNull(candidato);
        if (candidato.PoliticaAsiento != PoliticaAsiento.AsignacionAutomatica
            || string.IsNullOrWhiteSpace(candidato.SalidaId)
            || !candidato.OrdenEmbarque.HasValue
            || !candidato.OrdenDesembarque.HasValue
            || candidato.OrdenEmbarque.Value >= candidato.OrdenDesembarque.Value
            || (compararAsiento && !candidato.NumeroAsiento.HasValue))
        {
            return _ => false;
        }

        var intentoId = candidato.IntentoId;
        var salidaId = candidato.SalidaId;
        var numeroAsiento = candidato.NumeroAsiento.GetValueOrDefault();
        var embarque = candidato.OrdenEmbarque.Value;
        var desembarque = candidato.OrdenDesembarque.Value;

        if (!compararAsiento)
        {
            return existente => existente.IntentoId != intentoId
                && existente.PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica
                && existente.SalidaId == salidaId
                && existente.OrdenEmbarque.HasValue
                && existente.OrdenDesembarque.HasValue
                && embarque < existente.OrdenDesembarque.Value
                && existente.OrdenEmbarque.Value < desembarque;
        }

        return existente => existente.IntentoId != intentoId
            && existente.PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica
            && existente.SalidaId == salidaId
            && existente.NumeroAsiento == numeroAsiento
            && existente.OrdenEmbarque.HasValue
            && existente.OrdenDesembarque.HasValue
            && embarque < existente.OrdenDesembarque.Value
            && existente.OrdenEmbarque.Value < desembarque;
    }
}
