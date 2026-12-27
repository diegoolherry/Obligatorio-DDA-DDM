using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Operational;
using API_Berruti.Services.Vehiculos;

namespace API_Berruti.Services.Operational;

// FIN-002 S9: el servicio valida y delega la regla de reasignación en ReasignacionVehiculo (S4, S7).
public class SalidasService(ISalidasRepository repository) : ISalidasService
{
    public async Task<IReadOnlyList<VehiculoDto>> ListarVehiculosAsync()
        => (await repository.ListarVehiculosAsync()).Select(ToDto).ToArray();

    public async Task<VehiculoDto> CambiarMaximoParadosAsync(string vehiculoId, int maximo, string actorIdentificadorPublico, DateTime fechaUtc)
    {
        if (maximo is < 0 or > Vehiculo.MaximoParadosPermitido)
            throw new ArgumentException($"El máximo de parados debe estar entre 0 y {Vehiculo.MaximoParadosPermitido}.");
        return ToDto(await repository.CambiarMaximoParadosAsync(vehiculoId, maximo, actorIdentificadorPublico, fechaUtc));
    }

    private static VehiculoDto ToDto(Vehiculo v) =>
        new() { Id = v.Id, Nombre = v.Nombre, CantidadAsientos = v.CantidadAsientos, MaximoParados = v.MaximoParados };

    public async Task<IReadOnlyList<SalidaVehiculoDto>> ListarAsync(DateOnly fecha)
    {
        var vehiculos = (await repository.ListarVehiculosAsync()).ToDictionary(v => v.Id);
        return (await repository.ListarPorFechaAsync(fecha)).Select(s => ToDto(s, s.VehiculoId is { } id && vehiculos.TryGetValue(id, out var v) ? v : null)).ToArray();
    }

    public async Task<SalidaVehiculoDto> CambiarVehiculoAsync(string salidaId, string vehiculoId)
    {
        var vehiculo = await repository.BuscarVehiculoAsync(vehiculoId) ?? throw new ArgumentException($"El vehículo {vehiculoId} no existe.");
        var salida = await repository.ReasignarVehiculoAsync(salidaId, vehiculo,
            (actuales, usados) => ReasignacionVehiculo.Planificar(salidaId, actuales, usados, vehiculo));
        return ToDto(salida, vehiculo);
    }

    private static SalidaVehiculoDto ToDto(Salida salida, Vehiculo? vehiculo) => new()
    {
        SalidaId = salida.Id,
        Fecha = salida.Fecha,
        VehiculoId = salida.VehiculoId,
        CantidadAsientos = vehiculo?.CantidadAsientos
    };
}
