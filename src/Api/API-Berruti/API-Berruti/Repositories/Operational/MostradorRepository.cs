using API_Berruti.Data;
using API_Berruti.DTOs.Authentication;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Operational;

public sealed class MostradorRepository(BerrutiDbContext contexto) : IMostradorRepository
{
    public Task<VendedorRegistro?> BuscarVendedorAsync(string identificadorPublico, CancellationToken cancellationToken) =>
        (from cuenta in contexto.Usuarios.AsNoTracking()
         join membresia in contexto.UsuariosRoles.AsNoTracking() on cuenta.Identificador equals membresia.UsuarioId
         join rol in contexto.Roles.AsNoTracking() on membresia.RolId equals rol.Identificador
         join vinculo in contexto.VendedoresAgencia.AsNoTracking() on cuenta.Identificador equals vinculo.UsuarioId into vinculos
         from vinculo in vinculos.DefaultIfEmpty()
         join agencia in contexto.Agencias.AsNoTracking() on vinculo.AgenciaId equals agencia.Id into agencias
         from agencia in agencias.DefaultIfEmpty()
         where cuenta.IdentificadorPublico == identificadorPublico && cuenta.Activo && rol.Nombre == nameof(RolIngreso.Vendedor)
         select new VendedorRegistro(cuenta.Identificador, agencia == null ? null : agencia.Id, agencia == null ? null : agencia.Nombre))
        .SingleOrDefaultAsync(cancellationToken);
}
