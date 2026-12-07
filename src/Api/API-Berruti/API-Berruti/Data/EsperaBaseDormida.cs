namespace API_Berruti.Data;

// FIN-024: en la capa gratuita de Railway MySQL se duerme tras un rato sin uso y rechaza conexiones mientras despierta
// (unos 5 a 7 s). Si la base no respondió en los últimos 30 s, se la espera antes de atender el pedido.
public sealed class VigiliaBase(TimeProvider reloj)
{
    public static readonly TimeSpan Ventana = TimeSpan.FromSeconds(30);
    private const int Sondeos = 8;
    private static readonly TimeSpan EntreSondeos = TimeSpan.FromSeconds(1);
    private long _ultimoContacto = long.MinValue;

    public async Task<bool> AsegurarAsync(Func<Task<bool>> puedeConectar, Func<TimeSpan, Task> demorar)
    {
        var ultimo = Interlocked.Read(ref _ultimoContacto);
        if (ultimo != long.MinValue && reloj.GetUtcNow().UtcTicks - ultimo < Ventana.Ticks) return true;
        // Si no despierta a tiempo, el pedido sigue y falla como antes; no se oculta el error.
        var lista = await InicializacionDespliegue.EsperarBaseAsync(puedeConectar, Sondeos, EntreSondeos, demorar);
        if (lista) Registrar();
        return lista;
    }

    public void Registrar() => Interlocked.Exchange(ref _ultimoContacto, reloj.GetUtcNow().UtcTicks);
}

public class EsperaBaseDormida(RequestDelegate siguiente, VigiliaBase vigilia)
{
    public async Task InvokeAsync(HttpContext contexto, BerrutiDbContext baseDatos)
    {
        var cancelacion = contexto.RequestAborted;
        await vigilia.AsegurarAsync(() => baseDatos.Database.CanConnectAsync(cancelacion), espera => Task.Delay(espera, cancelacion));
        await siguiente(contexto);
        if (contexto.Response.StatusCode < 500) vigilia.Registrar();
    }
}
