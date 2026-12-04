using API_Berruti.Models.Operational;

namespace API_Berruti.Services.Vehiculos;

// FIN-002: el vehículo asignado determina los asientos de cada salida. Cada llamada crea filas nuevas con el
// SalidaId de su salida, así dos salidas del mismo vehículo tienen inventarios independientes.
// La reasignación de vehículo de una salida existente no está implementada: su política está pendiente de acuerdo.
public static class InventarioSalida
{
    public static List<AsientoSalida> CrearAsientos(Salida salida, Vehiculo? vehiculo)
    {
        if (string.IsNullOrEmpty(salida.VehiculoId))
            throw new ConfiguracionAsientosException($"La salida {salida.Id} no tiene vehículo asignado: no se ofrece un plano de asientos.");
        if (vehiculo is null)
            throw new ConfiguracionAsientosException($"No se encontró el vehículo {salida.VehiculoId} de la salida {salida.Id}.");
        if (vehiculo.Id != salida.VehiculoId)
            throw new ConfiguracionAsientosException($"El vehículo {vehiculo.Id} no es el asignado a la salida {salida.Id} ({salida.VehiculoId}).");

        return PlanosAsientos.Construir(vehiculo.CantidadAsientos)
            .Select(a => new AsientoSalida { SalidaId = salida.Id, NumeroAsiento = a.Numero })
            .ToList();
    }
}
