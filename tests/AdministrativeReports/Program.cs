using System.Reflection;
using API_Berruti.Controllers.Administration;
using API_Berruti.DTOs.Administration;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Administration;
using API_Berruti.Services.Administration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

var fallos = 0;
void Comprobar(string nombre, bool resultado)
{
    Console.WriteLine($"{(resultado ? "PASS" : "FAIL")}: {nombre}");
    if (!resultado) fallos++;
}

var tipoController = typeof(ConsultasOperativasController);
var authorize = tipoController.GetCustomAttribute<AuthorizeAttribute>();
var route = tipoController.GetCustomAttribute<RouteAttribute>();
Comprobar("el endpoint es de consultas operativas y exige Administrador",
    route?.Template == "api/administracion/consultas-operativas" && authorize?.Roles == "Administrador");
var action = tipoController.GetMethod(nameof(ConsultasOperativasController.ListarPagos));
Comprobar("la consulta de pagos usa GET", action?.GetCustomAttribute<HttpGetAttribute>()?.Template == "pagos");
var propiedades = typeof(PagoConsultaAdministrativaDto).GetProperties().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
Comprobar("el DTO omite IDs internos, datos de proveedor y secretos", propiedades.SetEquals([
    "PasajeroIdentificadorPublico", "ImporteEsperado", "ImportePagado", "Moneda", "Estado",
    "CreadoUtc", "ActualizadoUtc", "UltimaVerificacionUtc", "DevolucionSolicitadaUtc", "DevolucionConfirmadaUtc"]));

var pagos = await new ConsultasOperativasService(new RepositorioFalso()).ListarPagosAsync(CancellationToken.None);
Comprobar("el servicio mapea actor comprador, importes y estado existente", pagos.Count == 1
    && pagos[0].PasajeroIdentificadorPublico == "pasajero-publico"
    && pagos[0].Estado == EstadoPago.Aprobado && pagos[0].ImporteEsperado == 50m && pagos[0].ImportePagado == 45m);
return fallos == 0 ? 0 : 1;

sealed class RepositorioFalso : IConsultasOperativasRepository
{
    public Task<IReadOnlyList<PagoAdministrativoRegistro>> ListarPagosAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PagoAdministrativoRegistro>>([
            new("pasajero-publico", 50m, 45m, "UYU", EstadoPago.Aprobado, DateTime.UnixEpoch, DateTime.UnixEpoch, DateTime.UnixEpoch, null, null)]);
}
