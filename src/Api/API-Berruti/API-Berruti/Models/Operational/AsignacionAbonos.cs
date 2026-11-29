namespace API_Berruti.Models.Operational;

// MVP-006: conjunto de abonos de un pasajero para un itinerario y un mes calendario. Es la unidad de asignación,
// renovación y suspensión (L3, L5). La suspensión y el reemplazo viven aquí, no en cada abono.
public class AsignacionAbonos
{
    public string Id { get; set; } = Guid.NewGuid().ToString("D");
    // usuario.usuario_id del pasajero; nunca sale en una respuesta HTTP.
    public string PasajeroId { get; set; } = string.Empty;
    // Extremos del itinerario completo (origen y destino elegidos por el administrador).
    public string OrigenId { get; set; } = string.Empty;
    public string DestinoId { get; set; } = string.Empty;
    // Paradas del itinerario en orden, separadas por «|» (origen[|transbordo]|destino): identifica «el mismo itinerario».
    public string ClaveItinerario { get; set; } = string.Empty;
    // Mes calendario completo (L3): primer y último día, fechas locales de Uruguay.
    public DateTime VigenteDesde { get; set; }
    public DateTime VigenteHasta { get; set; }
    // 1 en la asignación inicial; cada renovación suma 1 (informativo: cuenta cuántas veces se renovó).
    public int Generacion { get; set; } = 1;
    // L5: suspender y reactivar afectan al conjunto entero.
    public bool Suspendida { get; set; }
    // Verdadero mientras el conjunto está vigente; NULL cuando una renovación lo reemplazó. MySQL no tiene índices
    // parciales: el índice único (pasajero, itinerario, mes, vigente) deja pasar muchos NULL pero un solo «verdadero»,
    // y así la base garantiza «a lo sumo un conjunto vigente por pasajero + itinerario + mes». Un CHECK lo mantiene
    // coherente con ReemplazadaUtc.
    public bool? Vigente { get; set; } = true;
    public DateTime CreadoUtc { get; set; }
    // Nulo = conjunto vigente (Vigente = verdadero). Con valor, una renovación lo reemplazó: el saldo sobrante se pierde (L5) y ya no se usa
    // ni se muestra. No es un quinto estado del abono: el estado sigue siendo Activo/Agotado/Vencido/Suspendido.
    public DateTime? ReemplazadaUtc { get; set; }
}
