using System.Security.Cryptography;
using API_Berruti.Models.Operational;

namespace API_Berruti.Services.Operational;

// Arma un conjunto de abonos: un abono por tramo, todos con las mismas unidades iniciales y saldo completo.
// La usan la asignación, la renovación y el sembrado local, para que los tres produzcan la misma forma.
public static class FabricaAbonos
{
    public const char SeparadorClave = '|';

    // Identidad del itinerario: sus paradas en orden (origen, [transbordo,] destino) o en el orden inverso, la que sea
    // menor. El sentido no cambia el itinerario (el par de paradas habilita ambos sentidos, RN-13): ida y vuelta
    // comparten clave.
    public static string Clave(IReadOnlyList<(string ExtremoA, string ExtremoB)> pares)
    {
        var paradas = pares.Select(p => p.ExtremoA).Append(pares[^1].ExtremoB).ToList();
        var directa = string.Join(SeparadorClave, paradas);
        paradas.Reverse();
        var inversa = string.Join(SeparadorClave, paradas);
        return string.CompareOrdinal(directa, inversa) <= 0 ? directa : inversa;
    }

    // Primer día del mes en curso en la zona horaria dada (la académica de Uruguay), no en la de la máquina ni en UTC.
    public static DateTime PrimerDiaDelMes(DateTime ahoraUtc, TimeZoneInfo zona)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(ahoraUtc, DateTimeKind.Utc), zona);
        return new DateTime(local.Year, local.Month, 1);
    }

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
