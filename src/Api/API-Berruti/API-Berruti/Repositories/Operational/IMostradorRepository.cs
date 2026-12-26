namespace API_Berruti.Repositories.Operational;

// AgenciaId y AgenciaNombre son nulos cuando el vendedor no tiene agencia.
public sealed record VendedorRegistro(string UsuarioId, string? AgenciaId, string? AgenciaNombre);

public interface IMostradorRepository
{
    // Nulo si la cuenta no existe, está inactiva o hoy no tiene el rol Vendedor.
    Task<VendedorRegistro?> BuscarVendedorAsync(string identificadorPublico, CancellationToken cancellationToken);
}
