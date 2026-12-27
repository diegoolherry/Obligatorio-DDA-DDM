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

        var ocupaciones = await OcupacionAsientosCompra.AsientosAsync(_contexto, [salidaId], ahoraUtc, cancellationToken);

        return new PlanoAsientosServicio(servicio.Id, salidaId, servicio.OrdenEmbarque.Value, servicio.OrdenDesembarque.Value,
            inventario, ocupaciones);
    }
}
