using System.Globalization;
using API_Berruti.Repositories.Catalogo;

namespace API_Berruti.Services.Catalogo;

// Rango contiguo de identificadores SA- para un lote: una sola reserva del contador en vez de un viaje por salida.
public static class IdsSalida
{
    public const string Prefijo = "SA-";
    public const int Maximo = 50000;

    // Los siguientes `cantidad` ids a partir de `ultimo` (el valor actual del contador); el contador pasa a ultimo + cantidad.
    public static IReadOnlyList<string> Reservar(int ultimo, int cantidad)
    {
        if (ultimo < 0 || ultimo > Maximo) throw new ArgumentOutOfRangeException(nameof(ultimo), "Contador fuera de rango.");
        if (cantidad < 0) throw new ArgumentOutOfRangeException(nameof(cantidad));
        if (ultimo + cantidad > Maximo)
            throw new ContadorSalidasException($"El contador de salidas no alcanza: quedan {Maximo - ultimo} identificadores y se piden {cantidad}.");
        return Enumerable.Range(ultimo + 1, cantidad).Select(n => Prefijo + n.ToString(CultureInfo.InvariantCulture)).ToList();
    }
}
