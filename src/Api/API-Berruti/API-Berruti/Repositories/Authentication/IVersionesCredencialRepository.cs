namespace API_Berruti.Repositories.Authentication;

public interface IVersionesCredencialRepository
{
    // null: no hay usuario con ese identificador público.
    Task<int?> ConsultarAsync(string identificadorPublico, CancellationToken cancellationToken);
}
