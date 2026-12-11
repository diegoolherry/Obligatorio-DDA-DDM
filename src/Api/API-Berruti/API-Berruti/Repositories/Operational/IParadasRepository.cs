using API_Berruti.Models.Operational;

namespace API_Berruti.Repositories.Operational;

public interface IParadasRepository
{
    Task<List<Parada>> ListarAsync();
    Task<Parada?> BuscarAsync(string id);
    Task AgregarAsync(Parada parada);
    Task GuardarAsync();
    Task GuardarConAuditoriaAsync(string actorIdentificadorPublico, DateTime fechaUtc, string accion, string objetivo, string detalle);
    Task EliminarAsync(Parada parada);
}
