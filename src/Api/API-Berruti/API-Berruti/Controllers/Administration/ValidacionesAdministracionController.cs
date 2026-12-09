using API_Berruti.DTOs.Administration;
using API_Berruti.Services.Administration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API_Berruti.Controllers.Administration;

[ApiController, Route("api/administracion/validaciones"), Authorize(Roles = "Administrador")]
public sealed class ValidacionesAdministracionController(IValidacionesAdministracionService servicio) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ValidacionConsultaAdministrativaDto>>> Listar(
        CancellationToken cancellationToken) =>
        Ok(await servicio.ListarAsync(cancellationToken));
}
