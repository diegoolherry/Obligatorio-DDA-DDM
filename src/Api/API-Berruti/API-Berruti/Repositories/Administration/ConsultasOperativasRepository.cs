using API_Berruti.Data;
using API_Berruti.Models.Operational;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Administration;

public sealed class ConsultasOperativasRepository(BerrutiDbContext db) : IConsultasOperativasRepository
{
    public async Task<IReadOnlyList<PagoAdministrativoRegistro>> ListarPagosAsync(CancellationToken cancellationToken) =>
        await (from pago in db.Set<Pago>().AsNoTracking()
               join intento in db.IntentosCompra.AsNoTracking() on pago.IntentoId equals intento.Id
               join pasajero in db.Usuarios.AsNoTracking() on intento.UsuarioId equals pasajero.Identificador
               orderby pago.CreadoUtc descending
               select new PagoAdministrativoRegistro(
                   pasajero.IdentificadorPublico,
                   pago.ImporteEsperado,
                   pago.ImportePagado,
                   pago.Moneda,
                   pago.Estado,
                   pago.CreadoUtc,
                   pago.ActualizadoUtc,
                   pago.UltimaVerificacionUtc,
                   pago.DevolucionSolicitadaUtc,
                   pago.DevolucionConfirmadaUtc))
            .ToListAsync(cancellationToken);
}
