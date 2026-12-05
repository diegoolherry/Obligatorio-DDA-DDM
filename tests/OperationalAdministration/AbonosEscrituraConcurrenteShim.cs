namespace API_Berruti.Repositories.Operational;

// AbonosService captura esta excepción; el original depende de MySql.Data, que este arnés no referencia.
// El arnés nunca la construye.
public sealed class AbonosEscrituraConcurrenteException(Exception interna) : Exception("shim de compilación", interna)
{
}
