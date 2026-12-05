using API_Berruti.Data;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Administration;

public sealed class ValidacionesAdministracionRepository(BerrutiDbContext contexto)
    : IValidacionesAdministracionRepository
{
    public async Task<IReadOnlyList<ValidacionAdministrativaRegistro>> ListarAsync(CancellationToken cancellationToken) =>
        await (from validacion in contexto.ValidacionesProcesadas.AsNoTracking()
               join cobrador in contexto.Usuarios.AsNoTracking() on validacion.CobradorId equals cobrador.Identificador
               orderby validacion.CreadaUtc descending
               select new ValidacionAdministrativaRegistro(
                   cobrador.IdentificadorPublico,
                   validacion.CreadaUtc,
                   validacion.RespuestaJson))
            .ToListAsync(cancellationToken);
}
