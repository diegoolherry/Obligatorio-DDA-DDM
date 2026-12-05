using System.Reflection;
using API_Berruti.Controllers.Administration;
using API_Berruti.DTOs.Administration;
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

var controller = typeof(ValidacionesAdministracionController);
var authorize = controller.GetCustomAttribute<AuthorizeAttribute>();
var route = controller.GetCustomAttribute<RouteAttribute>();
Comprobar("la consulta exige Administrador", route?.Template == "api/administracion/validaciones"
    && authorize?.Roles == "Administrador");
var action = controller.GetMethod(nameof(ValidacionesAdministracionController.Listar));
Comprobar("la consulta usa GET", action?.GetCustomAttribute<HttpGetAttribute>() is not null);
var propiedades = typeof(ValidacionConsultaAdministrativaDto).GetProperties()
    .Select(propiedad => propiedad.Name).ToHashSet(StringComparer.Ordinal);
Comprobar("el DTO omite clave, JSON sin procesar y datos QR/internos", propiedades.SetEquals([
    "CobradorIdentificadorPublico", "CreadaUtc", "Tipo", "Resultado", "SaldoInicial", "SaldoRestante"]));

var fecha = DateTime.UnixEpoch;
var registros = await new ValidacionesAdministracionService(new RepositorioFalso([
    new("cobrador-publico", fecha, """
        {"tipo":"ticket","resultado":"valido","ticket":{"ticketId":"interno","servicioId":"servicio","tramoId":"tramo","origenNombre":"Origen","destinoNombre":"Destino","salida":"2026-12-04T10:00:00","llegada":"2026-12-04T11:00:00"},"usadoUtc":"1970-01-01T00:00:00Z"}
        """),
    new("cobrador-publico", fecha, """
        {"tipo":"ticket","resultado":"yaUtilizado","ticket":{"ticketId":"interno","servicioId":"servicio","tramoId":"tramo","origenNombre":"Origen","destinoNombre":"Destino","salida":"2026-12-04T10:00:00","llegada":"2026-12-04T11:00:00"},"usadoUtc":"1970-01-01T00:00:00Z"}
        """),
    new("cobrador-publico", fecha, """
        {"tipo":"abono","abono":{"resultado":"sinSaldo","abonoId":"interno","orden":1,"origenNombre":"Origen","destinoNombre":"Destino","iniciales":20,"saldo":0,"vigenteDesde":"2026-12-01","vigenteHasta":"2026-12-31"}}
        """),
    new("cobrador-publico", fecha, """
        {"tipo":"abono","abono":{"resultado":"sinSaldo","abonoId":"interno","orden":1,"origenNombre":"Origen","destinoNombre":"Destino","iniciales":20,"saldo":3,"vigenteDesde":"2026-12-01","vigenteHasta":"2026-12-31"}}
        """),
    new("cobrador-publico", fecha, "{ JSON inválido"),
    new("cobrador-publico", fecha, "{}"),
    new("cobrador-publico", fecha, "null"),
    new("cobrador-publico", fecha, """
        {"tipo":"ticket","resultado":"valido","ticket":{},"usadoUtc":"1970-01-01T00:00:00Z"}
        """),
    new("cobrador-publico", fecha, """
        {"tipo":"abono","abono":{"resultado":"valido","iniciales":20,"saldo":19}}
        """),
    new("cobrador-publico", fecha, """
        {"tipo":"abono","abono":{"resultado":"valido","abonoId":"interno","iniciales":"20","saldo":19}}
        """),
    new("cobrador-publico", fecha, """
        {"tipo":"abono","abono":{"resultado":"valido","abonoId":"interno","iniciales":20,"saldo":null}}
        """),
    new("cobrador-publico", fecha, """
        {"tipo":"ticket","resultado":"resultadoNuevo"}
        """)
])).ListarAsync(CancellationToken.None);

Comprobar("proyecta éxito de ticket con actor público y fecha", registros[0].Tipo == "Ticket"
    && registros[0].Resultado == "Válido" && registros[0].CobradorIdentificadorPublico == "cobrador-publico"
    && registros[0].CreadaUtc == fecha);
Comprobar("conserva el rechazo de ticket sin revelar el ID", registros[1].Tipo == "Ticket"
    && registros[1].Resultado == "Ya utilizado");
Comprobar("conserva el rechazo de abono y el saldo registrado", registros[2].Tipo == "Abono"
    && registros[2].Resultado == "Sin saldo" && registros[2].SaldoInicial == 20 && registros[2].SaldoRestante == 0);
Comprobar("sinSaldo con saldo positivo no afirma un estado imposible", registros[3].Tipo == "No disponible"
    && registros[3].Resultado == "No disponible" && registros[3].SaldoInicial is null && registros[3].SaldoRestante is null);
Comprobar("malformado, nulo, incompleto y estado desconocido se muestran no disponibles", registros.Skip(4).All(registro =>
    registro.Tipo == "No disponible" && registro.Resultado == "No disponible"
    && registro.SaldoInicial is null && registro.SaldoRestante is null));

return fallos == 0 ? 0 : 1;

sealed class RepositorioFalso(IReadOnlyList<ValidacionAdministrativaRegistro> registros) : IValidacionesAdministracionRepository
{
    public Task<IReadOnlyList<ValidacionAdministrativaRegistro>> ListarAsync(CancellationToken cancellationToken) =>
        Task.FromResult(registros);
}
