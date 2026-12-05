using API_Berruti.DTOs.Administration;
using API_Berruti.Repositories.Administration;

namespace API_Berruti.Services.Administration;

public sealed class UsuariosAdministracionService(IUsuariosAdministracionRepository repository) : IUsuariosAdministracionService
{
    public async Task<IReadOnlyList<UsuarioDirectorioDto>> ListarAsync(CancellationToken cancellationToken) =>
        (await repository.ListarAsync(cancellationToken))
            .Select(usuario => new UsuarioDirectorioDto(usuario.IdentificadorPublico, usuario.Correo, usuario.Rol))
            .ToList();
}
