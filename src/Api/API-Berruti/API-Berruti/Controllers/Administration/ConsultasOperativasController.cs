using API_Berruti.DTOs.Administration;
using API_Berruti.Services.Administration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API_Berruti.Controllers.Administration;

[ApiController, Route("api/administracion/consultas-operativas"), Authorize(Roles = "Administrador")]
public sealed class ConsultasOperativasController(IConsultasOperativasService service) : ControllerBase
{
    [HttpGet("pagos")]
    public async Task<ActionResult<IReadOnlyList<PagoConsultaAdministrativaDto>>> ListarPagos(CancellationToken cancellationToken) =>
        Ok(await service.ListarPagosAsync(cancellationToken));

}
