using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Operational;

namespace API_Berruti.Services.Operational;

public sealed class CancelacionesIntentoService : ICancelacionesIntentoService
{
    private const string MensajeCompraConfirmada = "La compra ya está confirmada; no se puede cancelar.";
    private const string MensajePagoAprobado = "El pago ya fue aprobado o está en proceso; verificá el pago en lugar de cancelar.";
    private const string MensajeNoVerificada = "No se pudo confirmar la cancelación con Mercado Pago. Reintentá en unos segundos.";

    private readonly IConfirmacionesCompraRepository _confirmaciones;
    private readonly ICancelacionesIntentoRepository _cancelaciones;
    private readonly IMercadoPagoCheckoutClient _checkout;
    private readonly TimeProvider _reloj;

    public CancelacionesIntentoService(
        IConfirmacionesCompraRepository confirmaciones,
        ICancelacionesIntentoRepository cancelaciones,
        IMercadoPagoCheckoutClient checkout,
        TimeProvider reloj)
    {
        _confirmaciones = confirmaciones;
        _cancelaciones = cancelaciones;
        _checkout = checkout;
        _reloj = reloj;
    }

    public async Task CancelarAsync(string identificadorPublico, string intentoId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(identificadorPublico))
            throw new ArgumentException("La identidad pública del pasajero es obligatoria.", nameof(identificadorPublico));
        if (string.IsNullOrWhiteSpace(intentoId))
            throw new ArgumentException("El identificador del intento es obligatorio.", nameof(intentoId));

        // ConsultarAsync valida que el intento sea del pasajero (KeyNotFoundException si no).
        var snapshot = await _confirmaciones.ConsultarAsync(identificadorPublico, intentoId, cancellationToken);
        if (snapshot is not null)
            await CerrarPagoAsync(identificadorPublico, snapshot, cancellationToken);

        // El repositorio revalida bajo el lock de intento_compra que no haya compra ni pago vivo antes de vencer el hold.
        await _cancelaciones.ExpirarHoldAsync(identificadorPublico, intentoId, cancellationToken);
    }

    /// <summary>
    /// Deja el pago actual en un estado terminal sin cobro (Rechazado) antes de liberar el hold. Con compra, pago aprobado,
    /// devolución o monto pagado se rechaza la cancelación sin tocar nada.
    /// </summary>
    private async Task CerrarPagoAsync(string identificadorPublico, ResultadoConciliacionPago snapshot, CancellationToken cancellationToken)
    {
        if (snapshot.Compra is not null)
            throw new CancelacionIntentoNoPermitidaException(MensajeCompraConfirmada);
        var pago = snapshot.Registro.Pago;
        if (pago.Estado is EstadoPago.Rechazado or EstadoPago.Devuelto)
            return;
        if (pago.Estado is not (EstadoPago.Pendiente or EstadoPago.Desconocido))
            throw new CancelacionIntentoNoPermitidaException(MensajePagoAprobado);
        if (pago.ClaveCreacion == Guid.Empty)
            throw new CancelacionIntentoNoVerificadaException(MensajeNoVerificada);

        var orden = await LeerOrdenAsync(pago, cancellationToken);
        if (orden.ImportePagado != 0m || orden.Estado is not (EstadoPago.Pendiente or EstadoPago.Rechazado))
            throw new CancelacionIntentoNoPermitidaException(MensajePagoAprobado);

        if (orden.Estado == EstadoPago.Pendiente)
        {
            OrdenCheckoutMercadoPago cancelada;
            try
            {
                cancelada = await _checkout.CancelarOrdenAsync(
                    orden.Id,
                    ConciliacionesPagoService.ClaveCancelacion(pago.ClaveCreacion),
                    pago.ReferenciaExterna,
                    pago.ImporteEsperado,
                    cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ConciliacionesPagoService.EsFalloDelProveedor(ex))
            {
                throw new CancelacionIntentoNoVerificadaException(MensajeNoVerificada);
            }
            if (!ConciliacionesPagoService.EsCancelacionVerificada(cancelada, orden, pago))
                throw new CancelacionIntentoNoVerificadaException(MensajeNoVerificada);
            orden = cancelada;
        }

        ResultadoConciliacionPago resultado;
        try
        {
            resultado = await _confirmaciones.ConciliarAsync(identificadorPublico, pago.Id, orden, cancellationToken);
        }
        catch (InvalidOperationException)
        {
            // La orden leída no coincide con el pago guardado: no se libera el hold y el pasajero puede reintentar.
            throw new CancelacionIntentoNoVerificadaException(MensajeNoVerificada);
        }
        if (resultado.Compra is not null || resultado.Registro.Pago.Estado is not (EstadoPago.Rechazado or EstadoPago.Devuelto))
            throw new CancelacionIntentoNoPermitidaException(MensajePagoAprobado);
    }

    private async Task<OrdenCheckoutMercadoPago> LeerOrdenAsync(Pago pago, CancellationToken cancellationToken)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(pago.OrdenProveedorId))
                return await _checkout.ConsultarOrdenAsync(pago.OrdenProveedorId, pago.ReferenciaExterna, pago.ImporteEsperado, cancellationToken);

            var hastaUtc = _reloj.GetUtcNow().UtcDateTime;
            return await _checkout.BuscarOrdenAsync(
                       pago.ReferenciaExterna,
                       pago.CreadoUtc - ConciliacionesPagoService.MargenDesfaseReloj,
                       hastaUtc,
                       pago.ImporteEsperado,
                       cancellationToken)
                   ?? throw new CancelacionIntentoNoVerificadaException(MensajeNoVerificada);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ConciliacionesPagoService.EsFalloDelProveedor(ex))
        {
            throw new CancelacionIntentoNoVerificadaException(MensajeNoVerificada);
        }
    }
}
