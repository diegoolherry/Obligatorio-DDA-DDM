namespace API_Berruti.Models.Operational;

// Lectura interna de un abono con su conjunto y los nombres de sus paradas, para validar y responder al cobrador.
// No es un contrato HTTP. Vigente = el conjunto no fue reemplazado por una renovación.
public sealed record AbonoRegistroValidacion(
    string AbonoId,
    int Orden,
    string ExtremoAId,
    string ExtremoANombre,
    string ExtremoBId,
    string ExtremoBNombre,
    int Iniciales,
    int Saldo,
    DateTime VigenteDesde,
    DateTime VigenteHasta,
    bool Suspendida,
    bool Vigente);

// Par de paradas del tramo de un servicio.
public sealed record ParDeTramo(string OrigenId, string DestinoId);
