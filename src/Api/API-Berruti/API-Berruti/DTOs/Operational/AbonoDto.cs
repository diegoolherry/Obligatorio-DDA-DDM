using API_Berruti.Models.Operational;

namespace API_Berruti.DTOs.Operational;

// MVP-006. Contratos del administrador y del pasajero; las entidades Abono y AsignacionAbonos no salen por HTTP.

// Una opción de itinerario entre dos paradas: la lista ordenada de tramos que el administrador puede elegir.
public sealed class OpcionItinerarioAbonoDto
{
    public List<TramoAbonoDto> Tramos { get; set; } = [];
    // Parada de transbordo; nula en un itinerario directo.
    public ParadaDto? Transbordo { get; set; }
}

public sealed class TramoAbonoDto
{
    public int Orden { get; set; }
    public string TramoId { get; set; } = string.Empty;
    public ParadaDto Origen { get; set; } = new();
    public ParadaDto Destino { get; set; } = new();
}

public sealed class AsignarAbonosRequestDto
{
    // Correo exacto de la cuenta del pasajero (igual que el ingreso: sin recortar ni normalizar).
    public string CorreoPasajero { get; set; } = string.Empty;
    public string OrigenId { get; set; } = string.Empty;
    public string DestinoId { get; set; } = string.Empty;
    // Tramos del itinerario elegido, en orden, tal como los devolvió la lista de opciones.
    public List<string> TramoIds { get; set; } = [];
    // Mes calendario «yyyy-MM»: el actual o uno futuro, hora de Uruguay.
    public string Mes { get; set; } = string.Empty;
    // Unidades iniciales de cada abono, de 1 a 60.
    public int Unidades { get; set; }
}

public sealed class RenovarAbonosRequestDto
{
    // Mes calendario «yyyy-MM» del conjunto nuevo: el actual o uno futuro, hora de Uruguay.
    public string Mes { get; set; } = string.Empty;
    // Unidades iniciales de cada abono nuevo, de 1 a 60.
    public int Unidades { get; set; }
}

// Vista del administrador: sin QR ni identificadores internos de usuario.
public sealed class AsignacionAbonosDto
{
    public string Id { get; set; } = string.Empty;
    public string CorreoPasajero { get; set; } = string.Empty;
    public ParadaDto Origen { get; set; } = new();
    public ParadaDto Destino { get; set; } = new();
    public string Mes { get; set; } = string.Empty;
    public DateOnly VigenteDesde { get; set; }
    public DateOnly VigenteHasta { get; set; }
    public int Generacion { get; set; }
    public bool Suspendida { get; set; }
    public List<AbonoAdministracionDto> Abonos { get; set; } = [];
}

public sealed class AbonoAdministracionDto
{
    public string Id { get; set; } = string.Empty;
    public int Orden { get; set; }
    public ParadaDto Origen { get; set; } = new();
    public ParadaDto Destino { get; set; } = new();
    public int Iniciales { get; set; }
    public int Saldo { get; set; }
    public EstadoAbono Estado { get; set; }
}

public sealed class ListaAbonosPasajeroDto
{
    // Solo conjuntos vigentes (no reemplazados), el de mes más reciente primero.
    public IReadOnlyList<ConjuntoAbonosPasajeroDto> Conjuntos { get; set; } = [];
}

public sealed class ConjuntoAbonosPasajeroDto
{
    public string AsignacionId { get; set; } = string.Empty;
    public ParadaDto Origen { get; set; } = new();
    public ParadaDto Destino { get; set; } = new();
    public string Mes { get; set; } = string.Empty;
    public DateOnly VigenteDesde { get; set; }
    public DateOnly VigenteHasta { get; set; }
    public bool Suspendido { get; set; }
    public List<AbonoPasajeroDto> Abonos { get; set; } = [];
}

public sealed class AbonoPasajeroDto
{
    public string Id { get; set; } = string.Empty;
    public int Orden { get; set; }
    public ParadaDto Origen { get; set; } = new();
    public ParadaDto Destino { get; set; } = new();
    public DateOnly VigenteDesde { get; set; }
    public DateOnly VigenteHasta { get; set; }
    public int Iniciales { get; set; }
    public int Saldo { get; set; }
    public EstadoAbono Estado { get; set; }
    // L5: el QR solo viaja cuando el abono está activo y ya vigente; si no, es nulo y MotivoQrOculto explica por qué.
    public string? QrOpaco { get; set; }
    public string? MotivoQrOculto { get; set; }
}
