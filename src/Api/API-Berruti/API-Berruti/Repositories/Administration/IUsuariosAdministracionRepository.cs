namespace API_Berruti.Repositories.Administration;

public interface IUsuariosAdministracionRepository
{
    Task<IReadOnlyList<(string IdentificadorPublico, string Correo, string? Rol)>> ListarAsync(CancellationToken cancellationToken);
    Task<AsignacionRolRegistro> AsignarRolAsync(string identificadorPublico, string rol, string actorIdentificadorPublico, DateTime ahoraUtc, CancellationToken cancellationToken);
}

public sealed record AsignacionRolRegistro(string IdentificadorPublico, string Correo, string Rol, bool CambioRealizado);
