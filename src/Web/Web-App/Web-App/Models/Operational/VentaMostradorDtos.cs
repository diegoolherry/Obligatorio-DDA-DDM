using System.Text.Json.Serialization;
using Web_App.Models.Administration;
using Web_App.Models.Purchase;

namespace Web_App.Models.Operational;

// FIN-045-03: contrato de POST y GET /api/mostrador/ventas (docs/reference/api.md).
public sealed class SolicitudVentaMostradorDto
{
    public Guid ClaveVenta { get; init; }
    public IReadOnlyList<SeleccionTramoCompraDto> Tramos { get; init; } = [];
    public decimal ImporteEsperado { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Nombre { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Contacto { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AceptaParados { get; init; }
}

public sealed class VentaMostradorDto
{
    public string VentaId { get; set; } = string.Empty;
    public DateTime ConfirmadoUtc { get; set; }
    public decimal ImporteTotal { get; set; }
    public AgenciaDto? Agencia { get; set; }
    public List<TicketEmitidoDto> Tickets { get; set; } = [];
    // Solo los devuelve la consulta de la venta.
    public string? NombrePasajero { get; set; }
    public string? ContactoPasajero { get; set; }
}

public sealed record ResultadoVenta(VentaMostradorDto? Venta, int? EstadoHttp, string? Codigo = null, string? Motivo = null,
    decimal? ImporteActual = null, IReadOnlyList<TramoParadoDto>? Parados = null)
{
    // Sin respuesta utilizable: la venta puede haberse registrado.
    public bool SinRespuesta => Venta is null && (EstadoHttp is null or >= 500 or >= 200 and < 300);
}
