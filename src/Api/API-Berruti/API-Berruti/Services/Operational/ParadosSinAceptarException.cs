using API_Berruti.DTOs.Operational;

namespace API_Berruti.Services.Operational;

// FIN-048: no quedan asientos para algún tramo, hay lugar parado y la solicitud no lo aceptó. No se reservó ni cobró nada.
public sealed class ParadosSinAceptarException(IReadOnlyList<TramoItinerarioDto> tramos) : Exception(
    "No quedan asientos de " + string.Join(" y de ", tramos.Select(t => $"{t.Origen.Nombre} a {t.Destino.Nombre}"))
    + ": se viaja parado. Para continuar hay que aceptarlo.")
{
    public const string Codigo = "requiereViajarParado";

    // Cuerpo del 409: nombra cada tramo que iría parado.
    public object Cuerpo() => new
    {
        codigo = Codigo,
        mensaje = Message,
        tramos = tramos.Select(t => new { orden = t.Orden, servicioId = t.ServicioId, origenNombre = t.Origen.Nombre, destinoNombre = t.Destino.Nombre })
    };
}
