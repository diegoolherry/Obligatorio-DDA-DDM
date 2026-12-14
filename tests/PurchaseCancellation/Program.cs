using System.Reflection;
using System.Security.Claims;
using API_Berruti.Controllers.Operational;
using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Operational;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

var checks = 0;
var failures = 0;
void Check(bool condition, string name)
{
    checks++;
    if (condition) Console.WriteLine($"PASS: {name}");
    else { failures++; Console.Error.WriteLine($"FAIL: {name}"); }
}

var safeRejected = Payment("PG-rejected", EstadoPago.Rechazado);
var unknown = Payment("PG-unknown", EstadoPago.Desconocido);
var paid = Payment("PG-paid", EstadoPago.Aprobado, 12m);
var pendingWithOrder = Payment("PG-pending", EstadoPago.Pendiente, orderId: "order-created");
var canCancel = typeof(IntentosCompraRepository).GetMethod("PuedeCancelarPago", BindingFlags.Static | BindingFlags.NonPublic)!;
var canCancelAtProvider = typeof(IntentosCompraRepository).GetMethod("PuedeSolicitarCancelacionProveedor", BindingFlags.Static | BindingFlags.NonPublic)!;
bool Invoke(MethodInfo method, params object[] values) => (bool)method.Invoke(null, values)!;

Check(Invoke(canCancel, safeRejected, new[] { safeRejected }), "live-hold definitive unpaid rejection is eligible for release");
Check(!Invoke(canCancel, Payment("PG-partial", EstadoPago.Rechazado, 1m), new[] { Payment("PG-partial", EstadoPago.Rechazado, 1m) }), "paid amount prevents rejection-based release");
Check(!Invoke(canCancel, safeRejected, new[] { safeRejected, unknown }), "another unknown payment prevents release");
Check(!Invoke(canCancel, safeRejected, new[] { safeRejected, paid }), "another paid payment prevents release");
foreach (var blocker in new[] { Payment("PG-pending-other", EstadoPago.Pendiente), Payment("PG-approved-other", EstadoPago.Aprobado),
             Payment("PG-refund-pending-other", EstadoPago.DevolucionPendiente), Payment("PG-refunded-other", EstadoPago.Devuelto) })
    Check(!Invoke(canCancel, safeRejected, new[] { safeRejected, blocker }), $"another {blocker.Estado} payment prevents release");
Check(!Invoke(canCancelAtProvider, Payment("PG-pending", EstadoPago.Pendiente), new[] { pendingWithOrder }), "pending payment without a known order is not cancellable");
Check(Invoke(canCancelAtProvider, pendingWithOrder, new[] { pendingWithOrder }), "known unpaid pending order can enter provider verification");
Check(!Invoke(canCancelAtProvider, pendingWithOrder, new[] { pendingWithOrder, unknown }), "another unknown payment blocks provider cancellation");

var service = new FakeIntentosCompraService { Result = true };
var controller = new IntentosCompraController(service);
controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext
{
    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "passenger-1")], "test"))
} };
var noContent = await controller.Cancelar("IC-1");
Check(noContent is NoContentResult && service.Owner == "passenger-1" && service.Attempt == "IC-1", "authenticated owner identity and attempt reach cancellation service");
service.Result = false;
var conflict = await controller.Cancelar("IC-1");
Check(conflict is ConflictObjectResult, "unsafe cancellation maps to conflict without claiming release");
controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
Check(await controller.Cancelar("IC-1") is UnauthorizedResult && service.Calls == 2, "missing authenticated identity is rejected before service call");
Check(typeof(IntentosCompraController).GetCustomAttribute<AuthorizeAttribute>()?.Roles == "Pasajero", "cancellation remains passenger-role protected");

var repositorySource = await File.ReadAllTextAsync("src/Api/API-Berruti/API-Berruti/Repositories/Operational/IntentosCompraRepository.cs");
var cancellationRepositorySource = repositorySource[repositorySource.IndexOf("public async Task<bool> CancelarAsync", StringComparison.Ordinal)..repositorySource.IndexOf("internal static bool PuedeCancelarPago", StringComparison.Ordinal)];
Check(cancellationRepositorySource.Contains("item.Id == intentoId && item.UsuarioId == pasajeroId", StringComparison.Ordinal)
    && cancellationRepositorySource.IndexOf("BloquearIntentoAsync(intentoId", StringComparison.Ordinal) < cancellationRepositorySource.IndexOf("item.Id == intentoId && item.UsuarioId == pasajeroId", StringComparison.Ordinal),
    "repository verifies attempt ownership after acquiring the serialization lock");
Console.WriteLine($"Checks: {checks}; failures: {failures}");
return failures == 0 ? 0 : 1;

static Pago Payment(string id, EstadoPago state, decimal paid = 0m, string? orderId = null) => new()
{
    Id = id, IntentoId = "IC-1", Estado = state, ImportePagado = paid,
    ImporteEsperado = 50m, Moneda = "UYU", ClaveCreacion = Guid.NewGuid(), OrdenProveedorId = orderId
};

sealed class FakeIntentosCompraService : IIntentosCompraService
{
    public bool Result { get; set; }
    public string? Owner { get; private set; }
    public string? Attempt { get; private set; }
    public int Calls { get; private set; }
    public Task<bool> CancelarAsync(string identificadorPublico, string intentoId, CancellationToken cancellationToken = default)
    { Calls++; Owner = identificadorPublico; Attempt = intentoId; return Task.FromResult(Result); }
    public Task<CreacionIntento> CrearAsync(string identificadorPublico, IniciarIntentoCompraRequestDto solicitud, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    public Task<IniciarIntentoCompraResponseDto> ConsultarAsync(string identificadorPublico, string intentoId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
