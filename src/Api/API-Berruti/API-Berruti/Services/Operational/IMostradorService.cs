namespace API_Berruti.Services.Operational;

public sealed record VendedorAutorizado(string UsuarioId, string AgenciaId, string AgenciaNombre);

/// <summary>La cuenta no puede operar en el mostrador (403). Codigo: vendedorNoAutorizado o vendedorSinAgencia.</summary>
public sealed class VendedorNoAutorizadoException(string codigo, string mensaje) : Exception(mensaje)
{
    public string Codigo { get; } = codigo;
}

public interface IMostradorService
{
    // Toda operación de mostrador la llama primero: decide con la base y no con lo que diga el JWT.
    Task<VendedorAutorizado> AutorizarAsync(string identificadorPublico, CancellationToken cancellationToken);
}
