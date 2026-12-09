namespace API_Berruti.Repositories.Administration;

public interface IUsuariosAdministracionRepository
{
    Task<IReadOnlyList<(string IdentificadorPublico, string Correo, string? Rol)>> ListarAsync(CancellationToken cancellationToken);
}
