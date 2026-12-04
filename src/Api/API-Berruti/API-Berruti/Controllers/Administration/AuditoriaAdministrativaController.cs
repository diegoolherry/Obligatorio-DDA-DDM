using API_Berruti.DTOs.Administration;
using API_Berruti.Services.Administration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API_Berruti.Controllers.Administration;

[ApiController, Route("api/administracion/auditoria"), Authorize(Roles = "Administrador")]
public sealed class AuditoriaAdministrativaController(IAuditoriaAdministrativaService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AuditoriaConsultaDto>>> Listar(CancellationToken cancellationToken) =>
        Ok(await service.ListarAsync(cancellationToken));
}
