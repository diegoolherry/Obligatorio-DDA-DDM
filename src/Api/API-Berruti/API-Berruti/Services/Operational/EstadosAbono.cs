using API_Berruti.Models.Operational;

namespace API_Berruti.Services.Operational;

// Estado de un abono según docs/explanation/mvp.md: Activo, Agotado, Vencido o Suspendido. Se deriva, no se guarda:
// el saldo lo cambia el descuento atómico (T2b) y la fecha avanza sola, y un estado guardado se desfasaría de ambos.
// Prioridad: vencido (terminó el mes; ya no importa lo demás) > suspendido (L5, del conjunto) > agotado > activo.
public static class EstadosAbono
{
    public static EstadoAbono Calcular(bool suspendida, DateTime vigenteHasta, int saldo, DateTime hoyLocal)
    {
        if (hoyLocal.Date > vigenteHasta.Date) return EstadoAbono.Vencido;
        if (suspendida) return EstadoAbono.Suspendido;
        return saldo <= 0 ? EstadoAbono.Agotado : EstadoAbono.Activo;
    }
}
