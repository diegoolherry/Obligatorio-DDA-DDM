using System.Security.Cryptography;
using API_Berruti.Models.Operational;

namespace API_Berruti.Services.Operational;

// Arma un conjunto de abonos: un abono por tramo, todos con las mismas unidades iniciales y saldo completo.
// La usan la asignación, la renovación y el sembrado local, para que los tres produzcan la misma forma.
public static class FabricaAbonos
{
    public const char SeparadorClave = '|';

    // Paradas del itinerario en orden: origen, [transbordo,] destino.
    public static string Clave(IReadOnlyList<(string ExtremoA, string ExtremoB)> pares) =>
        string.Join(SeparadorClave, pares.Select(p => p.ExtremoA).Append(pares[^1].ExtremoB));

    public static (AsignacionAbonos Asignacion, List<Abono> Abonos) Construir(
        string pasajeroId,
        IReadOnlyList<(string ExtremoA, string ExtremoB)> pares,
        DateTime primerDiaDelMes,
        int unidades,
        int generacion,
        DateTime ahoraUtc)
    {
        if (pares.Count == 0) throw new ArgumentException("El itinerario necesita al menos un tramo.", nameof(pares));
        var desde = primerDiaDelMes.Date;
        var asignacion = new AsignacionAbonos
        {
            PasajeroId = pasajeroId,
            OrigenId = pares[0].ExtremoA,
            DestinoId = pares[^1].ExtremoB,
            ClaveItinerario = Clave(pares),
            VigenteDesde = desde,
            VigenteHasta = desde.AddMonths(1).AddDays(-1),
            Generacion = generacion,
            // Microsegundos, la precisión de datetime(6).
            CreadoUtc = new DateTime(ahoraUtc.Ticks - ahoraUtc.Ticks % 10, DateTimeKind.Utc)
        };
        var abonos = pares.Select((par, indice) => new Abono
        {
            AsignacionId = asignacion.Id,
            Orden = indice + 1,
            ExtremoAId = par.ExtremoA,
            ExtremoBId = par.ExtremoB,
            Iniciales = unidades,
            Saldo = unidades,
            QrOpaco = Convert.ToHexString(RandomNumberGenerator.GetBytes(32))
        }).ToList();
        return (asignacion, abonos);
    }
}
