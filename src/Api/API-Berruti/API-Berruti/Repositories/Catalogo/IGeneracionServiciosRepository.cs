using API_Berruti.Models.Operational;

namespace API_Berruti.Repositories.Catalogo;

// Otra generación guardó los mismos servicios al mismo tiempo (índice único ux_servicio_generado o ux_salida_generada).
public class GeneracionConcurrenteException(Exception interna)
    : Exception("Otra generación de servicios guardó los mismos datos al mismo tiempo.", interna);

// El contador de salidas (SA-) no permite reservar los identificadores que pide la generación.
public class ContadorSalidasException(string mensaje) : Exception(mensaje);

// FIN-017 T4: una salida fechada por generar con todo lo que le pertenece. El identificador SA- no se conoce hasta que
// el repositorio reserva el rango del lote; AsignarId lo propaga a la salida, sus paradas, sus asientos y sus servicios.
public class PlanSalida
{
    public required Salida Salida { get; init; }
    public List<ParadaSalida> Paradas { get; } = [];
    public List<AsientoSalida> Asientos { get; } = [];
    public List<Servicio> Servicios { get; } = [];

    public void AsignarId(string id)
    {
        Salida.Id = id;
        foreach (var p in Paradas) p.SalidaId = id;
        foreach (var a in Asientos) a.SalidaId = id;
        foreach (var s in Servicios) s.SalidaId = id;
    }
}

public interface IGeneracionServiciosRepository
{
    Task<List<Tramo>> ListarTramosAsync();
    Task<List<Vehiculo>> ListarVehiculosAsync();
    // Todas las tarifas (estimadas o no): la generación solo agrega las estimadas que faltan.
    Task<List<Tarifa>> ListarTarifasAsync();
    // Salidas fechadas creadas desde el catálogo (SalidaCatalogoId no nulo) con fecha en [desde, hasta].
    Task<List<Salida>> ListarSalidasGeneradasAsync(DateOnly desde, DateOnly hasta);
    // Servicios generados desde el catálogo con salida en [desde, hasta).
    Task<List<Servicio>> ListarGeneradosAsync(DateTime desde, DateTime hasta);
    // Guarda todo en una transacción: reserva con una sola actualización del contador los SA- de todas las salidas
    // nuevas, y agrega tramos, tarifas estimadas, salidas (con paradas, asientos y servicios) y los servicios de salidas ya existentes.
    // Actor nulo (reinicio local) = sin auditoría. Por cada tramo y servicio nuevo agrega una fila de auditoría_administrativa (actor y fecha UTC) en el mismo SaveChanges.
    // Lanza ActorAdministrativoInexistenteException (sin guardar nada) si el actor no existe, GeneracionConcurrenteException si choca con un índice único y ContadorSalidasException si el contador no alcanza.
    Task GuardarAsync(IReadOnlyList<Tramo> tramosNuevos, IReadOnlyList<Tarifa> tarifasNuevas, IReadOnlyList<PlanSalida> salidasNuevas, IReadOnlyList<Servicio> serviciosEnSalidasExistentes,
        string? actorIdentificadorPublico, DateTime fechaUtc);
}
