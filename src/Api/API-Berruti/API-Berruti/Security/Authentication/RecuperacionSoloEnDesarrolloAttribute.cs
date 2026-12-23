using API_Berruti.DTOs.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace API_Berruti.Security.Authentication;

// FIN-044: sin proveedor de correo real, la recuperación solo existe en Development. Corta antes de validar el cuerpo y de
// construir el servicio, así que no toca la base ni genera enlaces.
[AttributeUsage(AttributeTargets.Method)]
public sealed class RecuperacionSoloEnDesarrolloAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext contexto)
    {
        if (contexto.HttpContext.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment()) return;
        contexto.Result = new ObjectResult(new RespuestaErrorIngresoDto { Codigo = "recuperacionNoDisponible",
            Mensaje = "La recuperación de contraseña no está disponible en este entorno." })
        { StatusCode = StatusCodes.Status503ServiceUnavailable };
    }

    public void OnResourceExecuted(ResourceExecutedContext contexto) { }
}
