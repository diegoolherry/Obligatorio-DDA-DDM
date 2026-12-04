using API_Berruti.Data;
using API_Berruti.Models.Operational;
using API_Berruti.Services.Operational;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Operational;

public class AsientosServicioRepository : IAsientosServicioRepository
{
    private readonly BerrutiDbContext _contexto;

    public AsientosServicioRepository(BerrutiDbContext contexto)
    {
        _contexto = contexto;
    }

    public async Task<PlanoAsientosServicio?> BuscarPlanoAsync(string servicioId, DateTime ahoraUtc, CancellationToken cancellationToken = default)
    {
        var servicio = await _contexto.Servicios.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == servicioId, cancellationToken);
        if (servicio is null) return null;
        if (servicio.PoliticaAsiento != PoliticaAsiento.AsignacionAutomatica || servicio.SalidaId is null
            || servicio.OrdenEmbarque is null || servicio.OrdenDesembarque is null)
            throw new ServicioSinPlanoAsientosException();

        var salidaId = servicio.SalidaId;
        var inventario = await _contexto.AsientosSalida.AsNoTracking()
            .Where(asiento => asiento.SalidaId == salidaId)
            .Select(asiento => asiento.NumeroAsiento)
            .ToListAsync(cancellationToken);
        if (inventario.Count == 0) throw new ServicioSinPlanoAsientosException();

        var holds = await (from hold in _contexto.HoldsAsiento.AsNoTracking()
                           join intento in _contexto.IntentosCompra.AsNoTracking() on hold.IntentoId equals intento.Id
                           where hold.SalidaId == salidaId && intento.HoldVenceUtc > ahoraUtc
                           select new OcupacionAsiento(hold.SalidaId, hold.NumeroAsiento, hold.OrdenEmbarque, hold.OrdenDesembarque))
            .ToListAsync(cancellationToken);
        var vendidos = await OcupacionAsientosCompra.TicketsConfirmados(
                _contexto.Set<Ticket>().AsNoTracking(),
                _contexto.Set<CompraServicio>().AsNoTracking(),
                _contexto.TramosIntentoCompra.AsNoTracking())
            .Where(tramo => tramo.SalidaId == salidaId && tramo.NumeroAsiento.HasValue
                && tramo.OrdenEmbarque.HasValue && tramo.OrdenDesembarque.HasValue)
            .Select(tramo => new OcupacionAsiento(salidaId, tramo.NumeroAsiento!.Value, tramo.OrdenEmbarque!.Value, tramo.OrdenDesembarque!.Value))
            .ToListAsync(cancellationToken);

        return new PlanoAsientosServicio(servicio.Id, salidaId, servicio.OrdenEmbarque.Value, servicio.OrdenDesembarque.Value,
            inventario, holds.Concat(vendidos).ToList());
    }
}
