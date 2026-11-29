namespace API_Berruti.Services.Operational;

// MVP-006: la operación choca con el estado actual de los abonos (duplicado, conjunto ya reemplazado, mes terminado
// o una escritura concurrente que ganó). El controller la responde como 409 con este mensaje, que es seguro mostrar.
public sealed class AbonoConflictoException(string mensaje) : Exception(mensaje);
