using Web_App.Services.Purchase;

// FIN-039: el vencimiento del hold se muestra en hora de Uruguay (UTC-3) sin depender de la zona del servidor.
internal static class HoldDisplayChecks
{
    public static void Run(Action<bool, string> check)
    {
        var instante = new DateTime(2026, 12, 13, 19, 4, 0, DateTimeKind.Utc);
        check(FechasCompra.MostrarUruguay(instante) == "13/12/2026 16:04", "hold expiry 19:04Z is shown as 16:04 Uruguay time");
        check(FechasCompra.MostrarUruguay(new DateTime(2026, 12, 14, 2, 30, 0, DateTimeKind.Utc)) == "13/12/2026 23:30",
            "hold expiry after UTC midnight keeps the previous Uruguay day");
        check(FechasCompra.MostrarUruguay(new DateTime(2026, 12, 13, 19, 4, 0, DateTimeKind.Unspecified)) == "13/12/2026 16:04",
            "an unspecified-kind instant is treated as UTC");
    }
}
