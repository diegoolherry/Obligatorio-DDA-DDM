using System.Globalization;
using Web_App.Services.Abonos;

namespace Web_App.Services.Purchase;

public static class FechasCompra
{
    // FIN-039: instante UTC → hora de Uruguay (UTC-3 fijo), sin depender de la zona del servidor.
    public static string MostrarUruguay(DateTime fecha)
    {
        var utc = fecha.Kind == DateTimeKind.Utc ? fecha : DateTime.SpecifyKind(fecha, DateTimeKind.Utc);
        return (utc + MesesAbono.DesfaseUruguay).ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("es-UY"));
    }
}
