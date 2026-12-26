namespace API_Berruti.Repositories.Authentication;

public interface IRecuperacionRepository
{
    // false: hubo otro pedido hace menos del intervalo y se conserva el token vigente.
    Task<bool> GuardarAsync(string usuarioId, string tokenHash, DateTime ahoraUtc, TimeSpan vigencia, TimeSpan intervalo);
    // false: token desconocido, reemplazado, usado, vencido o cuenta inactiva; no cambia nada.
    Task<bool> RestablecerAsync(string tokenHash, string contrasenaNueva, DateTime ahoraUtc);
}
