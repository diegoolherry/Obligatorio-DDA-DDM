using API_Berruti.Models.Operational;

namespace API_Berruti.Repositories.Operational;

public interface IServiciosRepository
{
    Task<List<Servicio>> ListarAsync(DateOnly? dia = null);
    Task<Servicio?> BuscarAsync(string id);
    Task<bool> ExisteTramoAsync(string tramoId);
    Task AgregarAsync(Servicio servicio);
    Task GuardarAsync();
    Task GuardarConAuditoriaAsync(string actorIdentificadorPublico, DateTime fechaUtc, string accion, string objetivo, string detalle);
    Task EliminarAsync(Servicio servicio);
}
