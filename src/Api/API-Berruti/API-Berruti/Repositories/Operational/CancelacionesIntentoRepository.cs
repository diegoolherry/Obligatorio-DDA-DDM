using System.Data;
using API_Berruti.Data;
using API_Berruti.Models.Operational;
using API_Berruti.Services.Operational;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace API_Berruti.Repositories.Operational;

public sealed class CancelacionesIntentoRepository : ICancelacionesIntentoRepository
{
    private readonly BerrutiDbContext contexto;
    private readonly IIntentosCompraRepository intentos;
    private readonly TimeProvider reloj;

    public CancelacionesIntentoRepository(BerrutiDbContext contexto, IIntentosCompraRepository intentos, TimeProvider reloj)
    {
        this.contexto = contexto;
        this.intentos = intentos;
        this.reloj = reloj;
    }

    public async Task ExpirarHoldAsync(string identificadorPublico, string intentoId, CancellationToken cancellationToken = default)
    {
        // Valida que el intento exista y sea del pasajero antes de tomar el lock.
        await intentos.ConsultarAsync(identificadorPublico, intentoId, cancellationToken);

        await using var tx = await contexto.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            // Mismo lock que el inicio de pago y la conciliación: la cancelación se serializa con ambos.
            await BloquearIntentoAsync(intentoId, tx, cancellationToken);

            if (await contexto.Set<Compra>().AsNoTracking().AnyAsync(c => c.IntentoId == intentoId, cancellationToken))
                throw new CancelacionIntentoNoPermitidaException("La compra ya está confirmada; no se puede cancelar.");
            // Rechazado con monto pagado no debería existir; si aparece, se trata como pago vivo (defensivo).
            if (await contexto.Set<Pago>().AsNoTracking().AnyAsync(p => p.IntentoId == intentoId
                    && ((p.Estado != EstadoPago.Rechazado && p.Estado != EstadoPago.Devuelto)
                        || (p.Estado == EstadoPago.Rechazado && p.ImportePagado != 0m)), cancellationToken))
                throw new CancelacionIntentoNoPermitidaException("El intento tiene un pago en curso o aprobado; verificá el pago en lugar de cancelar.");

            var intento = await contexto.IntentosCompra.AsNoTracking()
                .Where(i => i.Id == intentoId)
                .Select(i => new { i.CreadoUtc, i.HoldVenceUtc })
                .SingleAsync(cancellationToken);
            var ahoraUtc = TruncarMicrosegundos(reloj.GetUtcNow().UtcDateTime);
            if (intento.HoldVenceUtc > ahoraUtc)
            {
                // ck_intento_compra_plazo exige hold_vence_utc > creado_utc: si se cancela en el mismo microsegundo
                // de la creación, el hold vence un microsegundo después.
                var nuevoVencimiento = ahoraUtc > intento.CreadoUtc ? ahoraUtc : intento.CreadoUtc.AddTicks(10);
                await contexto.IntentosCompra
                    .Where(i => i.Id == intentoId)
                    .ExecuteUpdateAsync(s => s.SetProperty(i => i.HoldVenceUtc, nuevoVencimiento), cancellationToken);
            }
            await tx.CommitAsync(cancellationToken);
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    private async Task BloquearIntentoAsync(string intentoId, IDbContextTransaction tx, CancellationToken cancellationToken)
    {
        await using var command = contexto.Database.GetDbConnection().CreateCommand();
        command.Transaction = tx.GetDbTransaction();
        command.CommandText = "SELECT intento_id FROM intento_compra WHERE intento_id = @id FOR UPDATE";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@id";
        parameter.Value = intentoId;
        command.Parameters.Add(parameter);
        if (await command.ExecuteScalarAsync(cancellationToken) is null)
            throw new KeyNotFoundException("El intento de compra no existe.");
    }

    private static DateTime TruncarMicrosegundos(DateTime valorUtc) =>
        new(valorUtc.Ticks - valorUtc.Ticks % 10, DateTimeKind.Utc);
}
