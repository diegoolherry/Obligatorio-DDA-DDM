using System.Globalization;
using System.Text;
using API_Berruti.Models.Operational;

namespace API_Berruti.Services.Correos;

// FIN-043: arma los correos simulados. No recibe tickets ni datos de pago del proveedor: no puede incluir QR ni credenciales.
// Salida y Llegada ya se guardan en hora local de Uruguay; no se convierten.
public static class ComposicionCorreos
{
    public static CorreoSaliente CompraConfirmada(
        Compra compra, string destinatario, IReadOnlyList<TramoIntentoCompra> tramos, ParametrosCorreos parametros)
    {
        var cuerpo = new StringBuilder($"Tu compra {compra.Id} está confirmada.\n\n");
        foreach (var tramo in tramos.OrderBy(t => t.Orden))
        {
            cuerpo.Append($"{tramo.OrigenNombre} → {tramo.DestinoNombre}\n")
                .Append($"Salida: {Hora(tramo.Salida)} · Llegada: {Hora(tramo.Llegada)}\n")
                .Append(tramo.Parado ? "Va parado\n\n" : tramo.NumeroAsiento is int asiento ? $"Asiento: {asiento}\n\n" : "Sin asiento asignado\n\n");
        }
        cuerpo.Append($"Importe: {Importe(compra.ImporteTotal)}\n\n").Append($"Mis compras: {parametros.MisCompras.AbsoluteUri}\n");
        return Crear(TipoCorreoSaliente.Compra, compra.PagoId, destinatario, $"Compra confirmada {compra.Id}",
            cuerpo.ToString(), compra.ConfirmadoUtc);
    }

    public static CorreoSaliente DevolucionConfirmada(
        Pago pago, string destinatario, IReadOnlyList<TramoIntentoCompra> tramos, ParametrosCorreos parametros)
    {
        var viaje = tramos.OrderBy(t => t.Orden).ToList();
        // El proveedor puede informar la devolución sin que se haya observado antes el importe pagado.
        var importe = pago.ImportePagado > 0 ? pago.ImportePagado : pago.ImporteEsperado;
        var cuerpo = "Confirmamos la devolución de tu pago.\n\n" +
            $"Viaje: {viaje[0].OrigenNombre} → {viaje[^1].DestinoNombre}, {Hora(viaje[0].Salida)}\n" +
            $"Importe: {Importe(importe)}\n\n" +
            $"Mis compras: {parametros.MisCompras.AbsoluteUri}\n";
        return Crear(TipoCorreoSaliente.Devolucion, pago.Id, destinatario, "Devolución confirmada", cuerpo,
            pago.DevolucionConfirmadaUtc!.Value);
    }

    private static CorreoSaliente Crear(
        TipoCorreoSaliente tipo, string pagoId, string destinatario, string asunto, string cuerpo, DateTime creadoUtc) =>
        new()
        {
            Tipo = tipo, PagoId = pagoId, Destinatario = destinatario, Asunto = asunto, Cuerpo = cuerpo,
            Estado = EstadoCorreoSaliente.Simulado, CreadoUtc = creadoUtc
        };

    private static string Hora(DateTime local) => local.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    // Formato fijo: no depende de los datos de globalización del servidor.
    private static string Importe(decimal importe) =>
        $"$ {importe.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',')} (UYU)";
}
