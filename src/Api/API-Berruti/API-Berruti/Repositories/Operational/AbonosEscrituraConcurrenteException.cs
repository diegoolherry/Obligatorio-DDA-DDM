using MySql.Data.MySqlClient;

namespace API_Berruti.Repositories.Operational;

// MVP-006: MySQL abortó la escritura por una espera de bloqueo vencida (1205) o un interbloqueo (1213): otra operación
// tenía las mismas filas. No es un error del servidor: el servicio la traduce al mismo conflicto de una escritura
// simultánea (409) para que el administrador reintente.
public sealed class AbonosEscrituraConcurrenteException(Exception interna)
    : Exception("MySQL abortó la escritura por un bloqueo o interbloqueo.", interna)
{
    private const int EsperaDeBloqueoVencida = 1205;
    private const int Interbloqueo = 1213;

    // Busca el MySqlException en la cadena de excepciones internas (EF lo envuelve en DbUpdateException).
    public static bool EsBloqueoOInterbloqueo(Exception error)
    {
        for (var e = error; e is not null; e = e.InnerException)
            if (e is MySqlException { Number: EsperaDeBloqueoVencida or Interbloqueo }) return true;
        return false;
    }
}
