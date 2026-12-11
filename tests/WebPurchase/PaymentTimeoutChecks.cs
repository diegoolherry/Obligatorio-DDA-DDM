using Web_App.Models.Operational;
using Web_App.Models.Purchase;
using Web_App.Services.Purchase;

// FIN-004 S7: solo la creación del pago espera más que el HttpClient global (15 s); el resto conserva el tiempo habitual.
internal static class PaymentTimeoutChecks
{
    private const string Quote = """{"intentoId":"IC-01","cotizacionOriginal":{"salida":"2026-11-18T09:00:00","llegada":"2026-11-18T10:00:00","precioTotal":125,"transbordo":null,"tramos":[]},"cotizacionActual":{"salida":"2026-11-18T09:00:00","llegada":"2026-11-18T10:00:00","precioTotal":125,"transbordo":null,"tramos":[]},"cambioPrecio":false,"huellaCotizacion":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","holdVenceEn":"2026-11-18T09:15:00Z"}""";

    public static async Task RunAsync(Action<bool, string> check)
    {
        var fingerprint = new string('a', 64);
        var timeout = new FakeSession(new RespuestaApiAdministracion(false, null, null, "La solicitud agotó el tiempo de espera. Reintentá."));
        var result = await new CompraCliente(timeout).IniciarPagoAsync("IC-01", fingerprint);
        check(timeout.Esperas.Count == 1 && timeout.Esperas[0].Ruta == "/api/intentos-compra/IC-01/pagos"
            && timeout.Esperas[0].Espera == TimeSpan.FromSeconds(60),
            "payment creation requests a 60 second wait for its own call");
        check(result.Tipo == TipoResultadoCompra.Ambiguo && timeout.Calls.Count == 1,
            "a payment creation timeout stays ambiguous without a second payment request");

        var other = new FakeSession(
            new(true, 200, Quote, "ok"),
            new(false, null, null, "timeout"));
        var client = new CompraCliente(other);
        await client.ObtenerCotizacionAsync("IC-01");
        var sync = await client.SincronizarPagoAsync("IC-01");
        check(other.Calls.Count == 2 && other.Esperas.Count == 0,
            "quote and sync calls keep the default timeout (no per-request wait)");
        check(sync.Tipo == TipoResultadoCompra.Ambiguo, "a sync timeout keeps its previous ambiguous handling");

        var conflict = new FakeSession(new(false, 409, null, "conflict"), new(true, 200, Quote, "ok"));
        await new CompraCliente(conflict).IniciarPagoAsync("IC-01", fingerprint);
        check(conflict.Esperas.Count == 1 && conflict.Calls.Count == 2,
            "the quote refresh after a payment conflict keeps the default timeout");
    }
}
