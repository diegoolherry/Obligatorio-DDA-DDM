using Web_App.Models.Operational;

namespace Web_App.Models.Abonos;

// MVP-006: copia de los contratos HTTP de abonos (docs/reference/api.md «Abonos»). No referencia las entidades de la API.
public enum EstadoAbono { Activo, Agotado, Vencido, Suspendido }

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
    public string CorreoPasajero { get; set; } = string.Empty;
    public string OrigenId { get; set; } = string.Empty;
    public string DestinoId { get; set; } = string.Empty;
    public List<string> TramoIds { get; set; } = [];
    public string Mes { get; set; } = string.Empty;
    public int Unidades { get; set; }
}

public sealed class RenovarAbonosRequestDto
{
    public string Mes { get; set; } = string.Empty;
    public int Unidades { get; set; }
}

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
    public List<ConjuntoAbonosPasajeroDto> Conjuntos { get; set; } = [];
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
    // Solo viaja con el abono activo y ya vigente; si no, es nulo y MotivoQrOculto dice por qué.
    public string? QrOpaco { get; set; }
    public string? MotivoQrOculto { get; set; }
}
