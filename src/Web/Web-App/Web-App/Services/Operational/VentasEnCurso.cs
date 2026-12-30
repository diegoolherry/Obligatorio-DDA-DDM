using Web_App.Models.Operational;

namespace Web_App.Services.Operational;

// FIN-045-03: scoped, solo memoria del circuito. Una venta sin confirmar conserva su clave aunque el vendedor cambie
// de página o vuelva a ingresar; otra cuenta no la recibe. No se guarda nada en el navegador: recargar la pierde.
public sealed class VentasEnCurso
{
    private readonly Dictionary<string, VentaEnCurso> _porCuenta = [];
    public bool HaySinConfirmar => _porCuenta.Values.Any(v => v.SinConfirmar is not null);
    public VentaEnCurso De(string cuenta) => _porCuenta.TryGetValue(cuenta, out var venta) ? venta : _porCuenta[cuenta] = new();
}

public sealed class VentaEnCurso
{
    public VentaPorConfirmar? SinConfirmar { get; set; }
    public VentaRegistrada? Registrada { get; set; }
    // Rechazo que llegó con el formulario ya cerrado: se muestra una vez al volver.
    public (VentaPorConfirmar Venta, ResultadoVenta Resultado)? Rechazo { get; set; }
    // De la cuenta y no del formulario: nunca hay más de un envío de la venta en vuelo.
    public bool Enviando { get; set; }
    // El formulario abierto, para que se entere de cómo terminó un envío hecho desde uno ya cerrado.
    public Func<Task>? AlTerminarAfuera { get; set; }
}

public sealed record VentaPorConfirmar(SolicitudVentaMostradorDto Solicitud, ItinerarioDto Viaje)
{
    // La API no contestó algún envío: la venta puede existir y la clave no se puede descartar.
    public bool SinRespuesta { get; set; }
    public string? Aviso { get; set; }
    // Tramos que se avisaron como parados al enviar.
    public IReadOnlyList<int> Avisados { get; init; } = [];
}

public sealed record VentaRegistrada(VentaMostradorDto Venta, IReadOnlyList<int> Avisados);
