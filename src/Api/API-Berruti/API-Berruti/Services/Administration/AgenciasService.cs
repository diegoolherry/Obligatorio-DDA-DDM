using API_Berruti.DTOs.Administration;
using API_Berruti.DTOs.Authentication;
using API_Berruti.Repositories.Administration;

namespace API_Berruti.Services.Administration;

public sealed class AgenciasService(IAgenciasRepository repository, TimeProvider reloj) : IAgenciasService
{
    public async Task<IReadOnlyList<AgenciaDto>> ListarAsync(CancellationToken cancellationToken) =>
        (await repository.ListarAsync(cancellationToken)).Select(a => new AgenciaDto(a.Id, a.Nombre)).ToList();

    public async Task<AgenciaDto> CrearAsync(string nombre, string actorIdentificadorPublico, CancellationToken cancellationToken)
    {
        var agencia = await repository.CrearAsync(nombre.Trim(), actorIdentificadorPublico, reloj.GetUtcNow().UtcDateTime, cancellationToken);
        return new AgenciaDto(agencia.Id, agencia.Nombre);
    }

    public async Task<AgenciaDto> RenombrarAsync(string agenciaId, string nombre, string actorIdentificadorPublico, CancellationToken cancellationToken)
    {
        var agencia = await repository.RenombrarAsync(agenciaId, nombre.Trim(), actorIdentificadorPublico, reloj.GetUtcNow().UtcDateTime, cancellationToken);
        return new AgenciaDto(agencia.Id, agencia.Nombre);
    }

    public async Task<VincularAgenciaRespuestaDto> VincularAsync(string identificadorPublico, string agenciaId, string actorIdentificadorPublico, CancellationToken cancellationToken)
    {
        var vinculo = await repository.VincularAsync(identificadorPublico, agenciaId, actorIdentificadorPublico, reloj.GetUtcNow().UtcDateTime, cancellationToken);
        return new VincularAgenciaRespuestaDto(new UsuarioDirectorioDto(vinculo.IdentificadorPublico, vinculo.Correo,
            nameof(RolIngreso.Vendedor), vinculo.AgenciaId), vinculo.CambioRealizado);
    }
}
