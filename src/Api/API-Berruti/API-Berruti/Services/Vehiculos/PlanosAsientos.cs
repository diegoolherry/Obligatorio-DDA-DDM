using API_Berruti.Models.Operational;

namespace API_Berruti.Services.Vehiculos;

public enum LadoAsiento { Izquierdo, Derecho }

// Posición 1 = ventanilla, 2 = pasillo.
public sealed record AsientoPlano(int Fila, LadoAsiento Lado, int Posicion, int Numero);

public sealed class ConfiguracionAsientosException(string mensaje) : Exception(mensaje);

// FIN-002: planos académicos 2+2 con pasillo central. Función pura: sin acceso a datos.
// Numeración por fila, de izquierda a derecha: ventanilla izquierda, pasillo izquierdo, pasillo derecho, ventanilla derecha
// (fila f: 4(f-1)+1 … 4f). Si la cantidad no es múltiplo de 4, la última fila tiene solo los dos asientos izquierdos.
// Cantidades fuera de las soportadas fallan: nunca se inventa un plano por defecto.
public static class PlanosAsientos
{
    public static IReadOnlyList<int> Soportadas { get; } = Vehiculo.ConfiguracionesSoportadas;

    public static IReadOnlyList<AsientoPlano> Construir(int cantidadAsientos)
    {
        if (!Soportadas.Contains(cantidadAsientos))
            throw new ConfiguracionAsientosException(
                $"No hay configuración de asientos para {cantidadAsientos}; las soportadas son {string.Join(", ", Soportadas)}.");

        var plano = new List<AsientoPlano>(cantidadAsientos);
        for (var numero = 1; numero <= cantidadAsientos; numero++)
        {
            var fila = (numero - 1) / 4 + 1;
            var columna = (numero - 1) % 4;
            plano.Add(new AsientoPlano(fila, columna < 2 ? LadoAsiento.Izquierdo : LadoAsiento.Derecho,
                columna is 0 or 3 ? 1 : 2, numero));
        }
        return plano;
    }
}
