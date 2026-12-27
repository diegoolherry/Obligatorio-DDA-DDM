using API_Berruti.Data;
using API_Berruti.Models.Operational;
using API_Berruti.Services.Operational;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Operational;

public sealed class DisponibilidadViajesRepository(BerrutiDbContext contexto) : IDisponibilidadViajesRepository
{
    public async Task<OcupacionViajes> LeerAsync(IReadOnlyCollection<string> servicioIds, DateTime ahoraUtc, CancellationToken cancellationToken)
    {
        var servicios = await contexto.Servicios.AsNoTracking().Where(s => servicioIds.Contains(s.Id)).ToListAsync(cancellationToken);
        var salidas = servicios.Where(s => s.PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica)
            .Select(s => s.SalidaId).OfType<string>().Distinct().ToList();
        var sinAsiento = servicios.Where(s => s.PoliticaAsiento == PoliticaAsiento.SinAsiento).Select(s => s.Id).ToList();
        var inventario = await contexto.AsientosSalida.AsNoTracking().Where(a => salidas.Contains(a.SalidaId)).ToListAsync(cancellationToken);
        var asientos = await OcupacionAsientosCompra.AsientosAsync(contexto, salidas, ahoraUtc, cancellationToken);
        var parados = await OcupacionAsientosCompra.Parados(contexto, salidas, ahoraUtc)
            .Select(t => new { t.SalidaId, t.OrdenEmbarque, t.OrdenDesembarque }).ToListAsync(cancellationToken);
        var maximos = await OcupacionAsientosCompra.MaximosParadosAsync(contexto, salidas, cancellationToken);
        var cupo = await OcupacionAsientosCompra.Cupo(contexto, sinAsiento, ahoraUtc)
            .GroupBy(t => t.ServicioId).Select(g => new { g.Key, Usado = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Usado, cancellationToken);
        return new OcupacionViajes(servicios, inventario, asientos,
            parados.Select(p => (p.SalidaId!, p.OrdenEmbarque!.Value, p.OrdenDesembarque!.Value)).ToList(), maximos, cupo);
    }
}
