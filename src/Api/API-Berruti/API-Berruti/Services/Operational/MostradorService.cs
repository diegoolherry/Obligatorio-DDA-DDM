using API_Berruti.Repositories.Operational;

namespace API_Berruti.Services.Operational;

public sealed class MostradorService(IMostradorRepository repositorio) : IMostradorService
{
    public async Task<VendedorAutorizado> AutorizarAsync(string identificadorPublico, CancellationToken cancellationToken)
    {
        var vendedor = await repositorio.BuscarVendedorAsync(identificadorPublico, cancellationToken)
            ?? throw new VendedorNoAutorizadoException("vendedorNoAutorizado", "La cuenta no puede operar en el mostrador.");
        if (vendedor.AgenciaId is null || vendedor.AgenciaNombre is null)
            throw new VendedorNoAutorizadoException("vendedorSinAgencia", "La cuenta no tiene una agencia asignada. Pedísela al administrador.");
        return new VendedorAutorizado(vendedor.UsuarioId, vendedor.AgenciaId, vendedor.AgenciaNombre);
    }
}
