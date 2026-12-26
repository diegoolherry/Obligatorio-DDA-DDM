using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using API_Berruti.DTOs.Operational;
using API_Berruti.Repositories.Administration;
using API_Berruti.Repositories.Operational;
using API_Berruti.Services.Location;

namespace API_Berruti.Services.Operational;

public sealed class VentasMostradorService(
    IVentasMostradorRepository ventas,
    IMostradorService mostrador,
    IIntentosCompraRepository intentos,
    IItinerariosService itinerarios,
    ParametrosUbicacion parametros,
    TimeProvider reloj) : IVentasMostradorService
{
    private const int LongitudMaximaDato = 100;

    public async Task<(VentaMostradorDto Venta, bool Reutilizada)> VenderAsync(
        string identificadorPublico, SolicitudVentaMostradorDto solicitud, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        if (solicitud.ClaveVenta is not { } clave || clave == Guid.Empty)
            throw new ArgumentException("La clave de la venta es obligatoria.");
        if (solicitud.ImporteEsperado is not { } esperado)
            throw new ArgumentException("El importe esperado es obligatorio.");
        // La misma validación de la selección que la compra web.
        var seleccion = new IniciarIntentoCompraRequestDto { Tramos = solicitud.Tramos };
        IntentosCompraService.ValidarSolicitud(identificadorPublico, seleccion);
        var nombre = Normalizar(solicitud.Nombre, "El nombre");
        var contacto = Normalizar(solicitud.Contacto, "El contacto");
        var pedida = new VentaPedida(clave, Huella(seleccion, esperado, nombre, contacto), nombre, contacto);

        var (ventaId, reutilizada) = await ventas.VenderAsync(identificadorPublico, pedida,
            () => mostrador.AutorizarAsync(identificadorPublico, cancellationToken),
            () => CotizarAsync(seleccion, esperado),
            cancellationToken);
        var detalle = await ventas.BuscarAsync(ventaId, null, cancellationToken)
            ?? throw new InvalidOperationException("La venta guardada no se pudo leer.");
        // La respuesta de la venta no lleva nombre ni contacto: se consultan aparte (D12).
        return (new VentaMostradorDto
        {
            VentaId = detalle.VentaId,
            ConfirmadoUtc = detalle.ConfirmadoUtc,
            ImporteTotal = detalle.ImporteTotal,
            Moneda = detalle.Moneda,
            MedioPago = detalle.MedioPago,
            Agencia = detalle.Agencia,
            Tickets = detalle.Tickets
        }, reutilizada);
    }

    public async Task<VentaMostradorDetalleDto> ConsultarAsync(
        string identificadorPublico, bool esAdministrador, string ventaId, CancellationToken cancellationToken)
    {
        var agenciaId = esAdministrador ? null : (await mostrador.AutorizarAsync(identificadorPublico, cancellationToken)).AgenciaId;
        IdentificadorRecibido.Exigir(ventaId);
        return await ventas.BuscarAsync(ventaId, agenciaId, cancellationToken)
            ?? throw new KeyNotFoundException();
    }

    // Precio y disponibilidad de la Web. Un servicio que ya salió no se vende, sea de hoy o de un día anterior (D8).
    private async Task<OfertaMostrador> CotizarAsync(IniciarIntentoCompraRequestDto seleccion, decimal esperado)
    {
        var ids = seleccion.Tramos.Select(t => t.ServicioId).ToArray();
        var servicios = await intentos.BuscarServiciosAsync(ids);
        bool YaSalio()
        {
            var ahora = TimeZoneInfo.ConvertTimeFromUtc(reloj.GetUtcNow().UtcDateTime, parametros.ZonaHoraria);
            return servicios.Any(s => s.Servicio.Salida <= ahora);
        }
        if (YaSalio()) throw new ServicioYaSalioException();

        ItinerarioDto itinerario;
        IReadOnlyDictionary<int, int> asientos;
        try
        {
            (itinerario, asientos) = await IntentosCompraService.CotizarSeleccionAsync(intentos, itinerarios, seleccion);
        }
        // La búsqueda lee el reloj otra vez y no ofrece lo que salió entre tanto: se informa como salido.
        catch (ArgumentException) when (YaSalio())
        {
            throw new ServicioYaSalioException();
        }
        if (itinerario.PrecioTotal <= 0m) throw new ArgumentException("El itinerario no tiene un importe para cobrar.");
        if (itinerario.PrecioTotal != esperado) throw new ImporteCambiadoException(itinerario.PrecioTotal);
        return new OfertaMostrador(itinerario, asientos);
    }

    // Recortado; vacío es nulo.
    private static string? Normalizar(string? valor, string campo)
    {
        var recortado = valor?.Trim();
        if (string.IsNullOrEmpty(recortado)) return null;
        return recortado.Length <= LongitudMaximaDato
            ? recortado
            : throw new ArgumentException($"{campo} admite hasta {LongitudMaximaDato} caracteres.");
    }

    private static string Huella(IniciarIntentoCompraRequestDto seleccion, decimal esperado, string? nombre, string? contacto) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            Tramos = seleccion.Tramos.OrderBy(t => t.Orden).Select(t => new { t.ServicioId, t.NumeroAsiento }),
            Importe = esperado.ToString("F2", CultureInfo.InvariantCulture),
            Nombre = nombre,
            Contacto = contacto
        }))));
}
