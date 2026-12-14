using System.Text.RegularExpressions;
using Web_App.Models.Operational;
using Web_App.Models.Purchase;
using Web_App.Services.Purchase;

// FIN-041 S1/S3/S6: cancelar el intento desde Blazor con la API compartida POST /api/intentos-compra/{id}/cancelacion.
internal static class CancelIntentChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        var ok = new FakeSession(new RespuestaApiAdministracion(true, 204, "", "Operación completada."));
        var success = await new CompraCliente(ok).CancelarIntentoAsync("IC-01");
        check(success.Tipo == TipoResultadoCompra.Exito, "204 cancels the attempt");
        check(ok.Calls.Count == 1 && ok.Calls[0].Metodo == HttpMethod.Post
            && ok.Calls[0].Ruta == "/api/intentos-compra/IC-01/cancelacion" && ok.Calls[0].Json is null,
            "cancellation is a bodyless POST to the shared contract route");

        var conflict = new FakeSession(new RespuestaApiAdministracion(false, 409, null, "fail", "El intento tiene un pago en curso o aprobado; verificá el pago en lugar de cancelar."));
        var conflicted = await new CompraCliente(conflict).CancelarIntentoAsync("IC-01");
        check(conflicted.Tipo == TipoResultadoCompra.Error && conflicted.EstadoHttp == 409
            && conflicted.Mensaje == "El intento tiene un pago en curso o aprobado; verificá el pago en lugar de cancelar.",
            "409 carries the API reason");
        var conflictNoReason = await new CompraCliente(new FakeSession(new RespuestaApiAdministracion(false, 409, null, "fail"))).CancelarIntentoAsync("IC-01");
        check(conflictNoReason.Tipo == TipoResultadoCompra.Error && !string.IsNullOrWhiteSpace(conflictNoReason.Mensaje) && !conflictNoReason.Mensaje.Contains("fail"),
            "409 without reason shows a safe message");

        var unconfirmed = await new CompraCliente(new FakeSession(new RespuestaApiAdministracion(false, 502, null, "fail"))).CancelarIntentoAsync("IC-01");
        check(unconfirmed.Tipo == TipoResultadoCompra.Error && unconfirmed.EstadoHttp == 502
            && unconfirmed.Mensaje == "No se pudo confirmar la cancelación con Mercado Pago. Reintentá.",
            "502 asks to retry the cancellation");

        foreach (var response in new RespuestaApiAdministracion?[]
        {
            new(false, null, null, "sin red"),
            new(false, 500, null, "fail"),
        })
        {
            var session = new FakeSession(response!);
            var ambiguous = await new CompraCliente(session).CancelarIntentoAsync("IC-01");
            check(ambiguous.Tipo == TipoResultadoCompra.Ambiguo && session.Calls.Count == 1,
                $"status {response!.EstadoHttp?.ToString() ?? "none"} leaves the outcome ambiguous without an automatic repeat");
        }

        var expired = await new CompraCliente(new FakeSession(new RespuestaApiAdministracion(false, 401, null, "x"))).CancelarIntentoAsync("IC-01");
        check(expired.Tipo == TipoResultadoCompra.Error && expired.Mensaje == "La sesión venció. Ingresá nuevamente.",
            "401 shows the session message");
        var badRequest = await new CompraCliente(new FakeSession(new RespuestaApiAdministracion(false, 400, null, "x"))).CancelarIntentoAsync("IC-01");
        check(badRequest.Tipo == TipoResultadoCompra.Error && badRequest.EstadoHttp == 400 && badRequest.Mensaje != "x" && !string.IsNullOrWhiteSpace(badRequest.Mensaje), "400 is a typed error with a safe message");
        var notFound = await new CompraCliente(new FakeSession(new RespuestaApiAdministracion(false, 404, null, "x"))).CancelarIntentoAsync("IC-01");
        check(notFound.Tipo == TipoResultadoCompra.Error && notFound.EstadoHttp == 404, "404 is a typed error");

        foreach (var id in new[] { "IC/01", "", " ", "IC 01" })
        {
            var session = new FakeSession();
            var invalid = await new CompraCliente(session).CancelarIntentoAsync(id);
            check(invalid.Tipo == TipoResultadoCompra.Error && session.Calls.Count == 0,
                $"invalid attempt id '{id}' makes no API call");
        }

        CheckRazor(check);
    }

    private static void CheckRazor(Action<bool, string> check)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src", "Web", "Web-App", "Web-App", "Components"))) root = root.Parent;
        check(root is not null, "repository root is found for cancel Razor checks");
        var razor = File.ReadAllText(Path.Combine(root!.FullName, "src", "Web", "Web-App", "Web-App", "Components", "Purchase", "CompraItinerario.razor"));
        check(razor.Contains("Cancelar compra") && razor.Contains("Sí, cancelar compra") && razor.Contains("No, seguir con la compra"),
            "purchase panel offers cancel with an inline confirmation");
        check(razor.Contains("¿Cancelar la compra?") && razor.Contains("Mercado Pago"), "confirmation explains the effect");
        check(razor.Contains("Cancelando la compra…") && razor.Contains("EstadoCompra.Cancelando"), "cancelling has a busy status text and state");
        check(razor.Contains("Cliente.CancelarIntentoAsync(_intento.IntentoId)"), "confirmation calls the cancel client for the known attempt");
        var after = razor[razor.IndexOf("Cliente.CancelarIntentoAsync", StringComparison.Ordinal)..];
        var tipoExito = after.IndexOf("TipoResultadoCompra.Exito", StringComparison.Ordinal);
        var finalizar = after.IndexOf("OnFinalizar.InvokeAsync", StringComparison.Ordinal);
        check(tipoExito >= 0 && finalizar > tipoExito, "OnFinalizar is invoked only after a successful cancellation");
        check(razor.Contains("Usá «Verificar pago»") && Regex.IsMatch(razor,
                @"EstadoHttp == 409[^?]*&&\s*_estado is EstadoCompra\.PagoPendiente or EstadoCompra\.ResultadoDesconocido\s*\?\s*resultado\.Mensaje \+ "" Usá «Verificar pago»"),
            "the «Verificar pago» hint after a 409 is gated on the states where that button is visible");
        check(razor.Contains("EstadoCompra.Confirmado or EstadoCompra.Devuelto or EstadoCompra.DevolucionPendiente"),
            "cancel is hidden for confirmed, refunded and pending-refund states");
        check(razor.Contains("EstadoCompra.Cancelando;") || razor.Contains("or EstadoCompra.Cancelando"), "cancelling is part of the busy state");
    }
}
