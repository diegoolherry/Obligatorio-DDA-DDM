using API_Berruti.DTOs.Operational;
using API_Berruti.Repositories.Operational;

namespace API_Berruti.Services.Operational;

// Consulta de solo lectura: informa disponibilidad del tramo, nunca reserva un asiento.
public class AsientosServicioService : IAsientosServicioService
{
    private readonly IAsientosServicioRepository _repository;
    private readonly TimeProvider _reloj;

    public AsientosServicioService(IAsientosServicioRepository repository, TimeProvider reloj)
    {
        _repository = repository;
        _reloj = reloj;
    }

    public async Task<AsientosServicioDto> ConsultarAsync(string servicioId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(servicioId))
            throw new ArgumentException("El identificador del servicio es obligatorio.", nameof(servicioId));
        var plano = await _repository.BuscarPlanoAsync(servicioId, _reloj.GetUtcNow().UtcDateTime, cancellationToken)
            ?? throw new KeyNotFoundException("El servicio no existe.");
        return new AsientosServicioDto
        {
            ServicioId = plano.ServicioId,
            SalidaId = plano.SalidaId,
            Asientos = DisponibilidadAsientos.Calcular(plano.SalidaId, plano.Inventario, plano.Ocupaciones,
                plano.OrdenEmbarque, plano.OrdenDesembarque).ToList()
        };
    }
}
