using API_Berruti.Models.Catalogo;
using API_Berruti.Models.Operational;

namespace API_Berruti.Repositories.Catalogo;

// Otro cambio guardó una clave repetida o tocó las mismas filas al mismo tiempo.
public class CatalogoConcurrenteException(Exception interna)
    : Exception("Otro cambio del catálogo se guardó al mismo tiempo; recargá y volvé a intentar.", interna);

// MVP-007-10: evento de auditoría que el servicio arma y el repositorio guarda en la misma transacción que el cambio.
// Actor es el identificador público del token; el repositorio lo resuelve y, si no existe, no escribe nada.
public sealed record AuditoriaCatalogo(string Actor, DateTime FechaUtc, string Accion, string Recurso, string Objetivo, string Detalle);

// FIN-008: escritura del catálogo. La lectura completa (incluidas las bajas) es ICatalogoRepository.
// Una baja se guarda como actualización con Activo = false.
public interface ICatalogoAdministracionRepository
{
    Task<Dictionary<string, int>> ContarServiciosPorSalidaAsync();
    Task<List<Vehiculo>> ListarVehiculosAsync();
    Task AgregarBloqueAsync(BloqueHorario bloque);
    Task ActualizarBloqueAsync(BloqueHorario bloque);
    Task AgregarRutaAsync(RutaCatalogo ruta, IReadOnlyList<ParadaRuta> paradas);
    // paradas null conserva las paradas actuales.
    Task ActualizarRutaAsync(RutaCatalogo ruta, IReadOnlyList<ParadaRuta>? paradas);
    // MVP-007-10: salidas, feriados y excepciones se guardan junto con su auditoría (ActorAdministrativoInexistenteException si el actor no existe).
    Task AgregarSalidaAsync(SalidaCatalogo salida, IReadOnlyList<HoraSalida> horas, AuditoriaCatalogo auditoria);
    Task ActualizarSalidaAsync(SalidaCatalogo salida, IReadOnlyList<HoraSalida> horas, AuditoriaCatalogo auditoria);
    // FIN-008-02: feriados y excepciones no tienen Servicios que dependan de ellos; se borran de verdad.
    Task AgregarFeriadoAsync(Feriado feriado, AuditoriaCatalogo auditoria);
    Task ActualizarFeriadoAsync(Feriado feriado, AuditoriaCatalogo auditoria);
    Task EliminarFeriadoAsync(DateTime fecha, AuditoriaCatalogo auditoria);
    Task AgregarExcepcionAsync(ExcepcionCalendario excepcion, AuditoriaCatalogo auditoria);
    Task ActualizarExcepcionAsync(ExcepcionCalendario excepcion, AuditoriaCatalogo auditoria);
    Task EliminarExcepcionAsync(string id, AuditoriaCatalogo auditoria);
}
