using System.Security.Claims;
using API_Berruti.DTOs.Operational;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace API_Berruti.Controllers.Operational;

// FIN-045-02: venta en efectivo. Los roles van por acción: solo un vendedor vende; la administración además consulta.
[ApiController, Route("api/mostrador/ventas")]
public sealed class VentasMostradorController(IVentasMostradorService service) : ControllerBase
{
    [HttpPost, Authorize(Roles = "Vendedor")]
    public async Task<ActionResult<VentaMostradorDto>> Vender(
        [FromBody] SolicitudVentaMostradorDto solicitud, CancellationToken cancellationToken)
    {
        var identificadorPublico = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(identificadorPublico)) return Unauthorized();
        try
        {
            var (venta, reutilizada) = await service.VenderAsync(identificadorPublico, solicitud, cancellationToken);
            // Una clave repetida devuelve la venta guardada: 200 en lugar de 201, mismo cuerpo.
            return reutilizada ? Ok(venta) : CreatedAtAction(nameof(Consultar), new { ventaId = venta.VentaId }, venta);
        }
        catch (VendedorNoAutorizadoException e)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { codigo = e.Codigo, mensaje = e.Message });
        }
        catch (ImporteCambiadoException e)
        {
            return Conflict(new { codigo = e.Codigo, mensaje = e.Message, importeActual = e.ImporteActual });
        }
        catch (ParadosSinAceptarException e)
        {
            return Conflict(e.Cuerpo());
        }
        catch (VentaRechazadaException e)
        {
            return Conflict(new { codigo = e.Codigo, mensaje = e.Message });
        }
        catch (Exception e) when (e is AsientoNoDisponibleException or AsientoSolicitadoNoDisponibleException)
        {
            return Conflict(new { codigo = "asientoNoDisponible", mensaje = "No queda el asiento pedido para ese viaje." });
        }
        catch (ArgumentException e)
        {
            return BadRequest(e.Message);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpGet("{ventaId}"), Authorize(Roles = "Vendedor,Administrador")]
    public async Task<ActionResult<VentaMostradorDetalleDto>> Consultar(string ventaId, CancellationToken cancellationToken)
    {
        var identificadorPublico = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(identificadorPublico)) return Unauthorized();
        try
        {
            return Ok(await service.ConsultarAsync(identificadorPublico, User.IsInRole("Administrador"), ventaId, cancellationToken));
        }
        catch (VendedorNoAutorizadoException e)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { codigo = e.Codigo, mensaje = e.Message });
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }
}
