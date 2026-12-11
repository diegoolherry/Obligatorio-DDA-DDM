using API_Berruti.DTOs.Administration;

namespace API_Berruti.Services.Administration;

public interface IUsuariosAdministracionService
{
    Task<IReadOnlyList<UsuarioDirectorioDto>> ListarAsync(CancellationToken cancellationToken);
    Task<AsignarRolRespuestaDto> AsignarRolAsync(string identificadorPublico, string rol, string actorIdentificadorPublico, CancellationToken cancellationToken);
}
