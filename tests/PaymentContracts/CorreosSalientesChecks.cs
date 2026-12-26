using API_Berruti.Models.Operational;
using API_Berruti.Services.Correos;
using Microsoft.Extensions.Configuration;

// FIN-043 (S1, S3, S4): contenido de los correos simulados y configuración del enlace. La unicidad, la reversión y la
// concurrencia dependen de la transacción MySQL y se comprueban en tests/MySqlPurchase.
static class CorreosSalientesChecks
{
    public static void Run(Action<bool, string> check)
    {
        var parametros = Desde("https://web.example.test/berruti");
        check(parametros.MisCompras.AbsoluteUri == "https://web.example.test/berruti/pasajero/compras",
            "email link is «Mis compras» under the configured public Web URL, keeping its path");
        check(Desde(null).MisCompras.AbsoluteUri == "https://localhost:7054/pasajero/compras" &&
              Desde("  ").MisCompras.AbsoluteUri == "https://localhost:7054/pasajero/compras",
            "missing Web URL configuration falls back to the local Web and never throws");
        check(Rechaza("web.example.test") && Rechaza("ftp://web.example.test"),
            "a Web URL that is not absolute http(s) is rejected when configuration is read");

        var tramos = new List<TramoIntentoCompra>
        {
            Tramo(1, "Ombúes", "Radial", new DateTime(2027, 3, 4, 8, 5, 0), new DateTime(2027, 3, 4, 8, 40, 0), null),
            Tramo(2, "Radial", "Colonia", new DateTime(2027, 3, 4, 23, 50, 0), new DateTime(2027, 3, 5, 0, 45, 0), 17)
        };
        var confirmado = new DateTime(2027, 3, 1, 12, 0, 0, DateTimeKind.Utc);
        var compra = new Compra { Id = "CO-7", PagoId = "PG-9", IntentoId = "IC-3", ImporteTotal = 1234.5m, ConfirmadoUtc = confirmado };
        var correo = ComposicionCorreos.CompraConfirmada(compra, "pasajero@example.test", tramos, parametros);
        check(correo.Tipo == TipoCorreoSaliente.Compra && correo.Estado == EstadoCorreoSaliente.Simulado && correo.PagoId == "PG-9" &&
              correo.Destinatario == "pasajero@example.test" && correo.CreadoUtc == confirmado,
            "purchase email is a simulated record for the passenger, keyed by the payment and dated at confirmation");
        check(correo.Asunto == "Compra confirmada CO-7", "purchase email subject names the purchase");
        check(correo.Cuerpo ==
              "Tu compra CO-7 está confirmada.\n\n" +
              "Ombúes → Radial\n" +
              "Salida: 04/03/2027 08:05 · Llegada: 04/03/2027 08:40\n" +
              "Sin asiento asignado\n\n" +
              "Radial → Colonia\n" +
              "Salida: 04/03/2027 23:50 · Llegada: 05/03/2027 00:45\n" +
              "Asiento: 17\n\n" +
              "Importe: $ 1234,50 (UYU)\n\n" +
              "Mis compras: https://web.example.test/berruti/pasajero/compras\n",
            "purchase email lists route, local times, seats, amount and the link, and nothing else (no QR)");

        var devuelto = new DateTime(2027, 3, 2, 15, 30, 0, DateTimeKind.Utc);
        var pago = new Pago { Id = "PG-9", ImporteEsperado = 1234.5m, ImportePagado = 1234.5m, DevolucionConfirmadaUtc = devuelto };
        var aviso = ComposicionCorreos.DevolucionConfirmada(pago, "pasajero@example.test", tramos, parametros);
        check(aviso.Tipo == TipoCorreoSaliente.Devolucion && aviso.Estado == EstadoCorreoSaliente.Simulado && aviso.PagoId == "PG-9" &&
              aviso.Destinatario == "pasajero@example.test" && aviso.CreadoUtc == devuelto && aviso.Asunto == "Devolución confirmada",
            "refund email is a simulated record for the passenger, keyed by the payment and dated at confirmation");
        check(aviso.Cuerpo ==
              "Confirmamos la devolución de tu pago.\n\n" +
              "Viaje: Ombúes → Colonia, 04/03/2027 08:05\n" +
              "Importe: $ 1234,50 (UYU)\n\n" +
              "Mis compras: https://web.example.test/berruti/pasajero/compras\n",
            "refund email states the trip, the refunded amount and the link");
        var sinImporte = new Pago { Id = "PG-10", ImporteEsperado = 90m, ImportePagado = 0m, DevolucionConfirmadaUtc = devuelto };
        check(ComposicionCorreos.DevolucionConfirmada(sinImporte, "a@example.test", tramos, parametros).Cuerpo.Contains("Importe: $ 90,00 (UYU)"),
            "a refund first observed without a recorded paid amount reports the order amount, never zero");
    }

    private static ParametrosCorreos Desde(string? url) => ParametrosCorreos.Desde(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Correos:UrlWeb"] = url }).Build());

    private static bool Rechaza(string url)
    {
        try { Desde(url); return false; }
        catch (InvalidOperationException) { return true; }
    }

    private static TramoIntentoCompra Tramo(int orden, string origen, string destino, DateTime salida, DateTime llegada, int? asiento) =>
        new() { Orden = orden, OrigenNombre = origen, DestinoNombre = destino, Salida = salida, Llegada = llegada, NumeroAsiento = asiento };
}
