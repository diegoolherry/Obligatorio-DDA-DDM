using System.Net;
using Web_App.Models.Authentication;
using Web_App.Models.Operational;
using Web_App.Models.Purchase;
using Web_App.Services.Authentication;
using Web_App.Services.Purchase;

internal static class SeatAvailabilityChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        const string response = """{"servicioId":"SV-01","salidaId":"SA-01","asientos":[{"numero":1,"disponible":true},{"numero":2,"disponible":false}]}""";
        var available = new SeatAvailabilitySession(new RespuestaApiAdministracion(true, 200, response, "ok"));
        var result = await new CompraCliente(available).ConsultarDisponibilidadAsientosAsync("SV-01");
        check(result.Tipo == TipoResultadoCompra.Exito, "seat availability returns success");
        check(result.Datos?.ServicioId == "SV-01" && result.Datos.SalidaId == "SA-01", "availability keeps authoritative service and departure IDs");
        check(result.Datos?.Asientos.Count == 2 && result.Datos.Asientos[0].Disponible && !result.Datos.Asientos[1].Disponible,
            "availability distinguishes available and occupied seats");
        check(available.Calls.Count == 1 && available.Calls[0].Metodo == HttpMethod.Get
            && available.Calls[0].Ruta == "/api/servicios/SV-01/asientos" && available.Calls[0].Json is null,
            "availability uses the public GET route without a request body");

        foreach (var malformedJson in new[]
        {
            "{\"servicioId\":\"SV-01\",\"salidaId\":\"SA-01\"}",
            "{\"servicioId\":\"SV-01\",\"salidaId\":\"SA-01\",\"asientos\":null}"
        })
        {
            var malformed = new SeatAvailabilitySession(new RespuestaApiAdministracion(true, 200, malformedJson, "ok"));
            var error = await new CompraCliente(malformed).ConsultarDisponibilidadAsientosAsync("SV-01");
            check(error.Tipo == TipoResultadoCompra.Error && error.Datos is null,
                "availability rejects missing or null seat arrays");
        }

        var empty = new SeatAvailabilitySession(new RespuestaApiAdministracion(true, 200,
            "{\"servicioId\":\"SV-01\",\"salidaId\":\"SA-01\",\"asientos\":[]}", "ok"));
        var emptyResult = await new CompraCliente(empty).ConsultarDisponibilidadAsientosAsync("SV-01");
        check(emptyResult.Tipo == TipoResultadoCompra.Exito && emptyResult.Datos?.Asientos.Count == 0,
            "availability accepts a present empty seat array");

        foreach (var status in new[] { (int)HttpStatusCode.NotFound, (int)HttpStatusCode.Conflict, 500 })
        {
            var failed = new SeatAvailabilitySession(new RespuestaApiAdministracion(false, status, null, "internal detail"));
            var error = await new CompraCliente(failed).ConsultarDisponibilidadAsientosAsync("SV-01");
            check(error.Tipo == TipoResultadoCompra.Error && error.EstadoHttp == status && error.Datos is null,
                $"HTTP {status} remains a typed availability error");
            check(!error.Mensaje.Contains("internal detail"), $"HTTP {status} does not expose API details");
        }

        var offline = new SeatAvailabilitySession(new RespuestaApiAdministracion(false, null, null, "offline"));
        var unavailable = await new CompraCliente(offline).ConsultarDisponibilidadAsientosAsync("SV-01");
        check(unavailable.Tipo == TipoResultadoCompra.Error && unavailable.EstadoHttp is null,
            "offline availability is a typed error");
    }
}

internal sealed class SeatAvailabilitySession(params RespuestaApiAdministracion[] responses) : ISesionCliente
{
    private readonly Queue<RespuestaApiAdministracion> responses = new(responses);
    public List<(HttpMethod Metodo, string Ruta, string? Json)> Calls { get; } = [];
    public EstadoSesion Estado => new(true, false, RolIngreso.Pasajero);
    public Task<ResultadoAutenticacion> IngresarAsync(SolicitudIngresoDto solicitud) => throw new NotImplementedException();
    public Task<ResultadoAutenticacion> SalirAsync() => throw new NotImplementedException();
    public Task<ResultadoAutenticacion> ConsultarIdentidadAsync() => throw new NotImplementedException();
    public Task<ResultadoAutenticacion> ProbarPasajeroAsync() => throw new NotImplementedException();
    public Task<ResultadoAutenticacion> ProbarAdministradorAsync() => throw new NotImplementedException();
    public Task<RespuestaApiAdministracion> SolicitarAdministradorAsync(HttpMethod metodo, string ruta, string? json = null) => throw new NotImplementedException();
    public Task<RespuestaApiAdministracion> SolicitarAutenticadaAsync(HttpMethod metodo, string ruta, string? json = null)
    {
        Calls.Add((metodo, ruta, json));
        return Task.FromResult(responses.Dequeue());
    }
    public void Descartar() { }
}
