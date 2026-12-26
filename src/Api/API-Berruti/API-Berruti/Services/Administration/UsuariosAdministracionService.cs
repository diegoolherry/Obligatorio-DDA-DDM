using API_Berruti.DTOs.Administration;
using API_Berruti.Repositories.Administration;

namespace API_Berruti.Services.Administration;

public sealed class UsuariosAdministracionService(IUsuariosAdministracionRepository repository, TimeProvider reloj) : IUsuariosAdministracionService
{
    public async Task<IReadOnlyList<UsuarioDirectorioDto>> ListarAsync(CancellationToken cancellationToken) =>
        (await repository.ListarAsync(cancellationToken))
            .Select(usuario => new UsuarioDirectorioDto(usuario.IdentificadorPublico, usuario.Correo, usuario.Rol, usuario.AgenciaId))
            .ToList();

    public async Task<AsignarRolRespuestaDto> AsignarRolAsync(string identificadorPublico, string rol, string actorIdentificadorPublico, CancellationToken cancellationToken)
    {
        var cambio = await repository.AsignarRolAsync(identificadorPublico, rol, actorIdentificadorPublico, reloj.GetUtcNow().UtcDateTime, cancellationToken);
        return new AsignarRolRespuestaDto(new UsuarioDirectorioDto(cambio.IdentificadorPublico, cambio.Correo, cambio.Rol, cambio.AgenciaId), cambio.CambioRealizado);
    }
}
