using API_Berruti.Data;
using API_Berruti.Models.Operational;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Operational;

public sealed class AbonosValidacionRepository : IAbonosValidacionRepository
{
    private readonly BerrutiDbContext _contexto;

    public AbonosValidacionRepository(BerrutiDbContext contexto)
    {
        _contexto = contexto;
    }

    public async Task<ParDeTramo?> BuscarParDelServicioAsync(string servicioId, CancellationToken cancellationToken = default) =>
        await (from servicio in _contexto.Servicios.AsNoTracking()
               where servicio.Id == servicioId
               join tramo in _contexto.Tramos.AsNoTracking() on servicio.TramoId equals tramo.Id
               select new ParDeTramo(tramo.OrigenId, tramo.DestinoId))
            .Cast<ParDeTramo?>().FirstOrDefaultAsync(cancellationToken);

    // Un solo UPDATE condicional: InnoDB bloquea la fila del abono y reevalúa «saldo > 0» con el valor confirmado, así de
    // dos escaneos sobre la última unidad solo uno afecta una fila y el saldo nunca baja de cero (además del CHECK
    // ck_abono_saldo). Un código inexistente, un conjunto reemplazado o suspendido, un día fuera del mes o un par de
    // paradas distinto afectan cero filas y no cambian nada. La lectura posterior va en la misma transacción: el saldo
    // devuelto es el de este escaneo aunque otro escaneo descuente justo después. qr_opaco se compara con la colación ascii_bin.
    public async Task<AbonoRegistroValidacion?> DescontarAsync(string qrOpaco, ParDeTramo tramo, DateTime hoyLocal, CancellationToken cancellationToken = default)
    {
        // MVP-006 L18: con una clave de idempotencia ya hay una transacción abierta (la del registro de la clave): el descuento
        // participa de ella y no la abre, la confirma ni la revierte. Sin ella, abre y cierra la suya como siempre.
        var propia = _contexto.Database.CurrentTransaction is null;
        await using var transaccion = propia ? await _contexto.Database.BeginTransactionAsync(cancellationToken) : null;
        var filas = await _contexto.Database.ExecuteSqlInterpolatedAsync($@"
UPDATE abono a
JOIN asignacion_abonos s ON s.asignacion_id = a.asignacion_id
SET a.saldo = a.saldo - 1
WHERE a.qr_opaco = {qrOpaco}
  AND a.saldo > 0
  AND s.vigente = 1
  AND s.suspendida = 0
  AND s.vigente_desde <= {hoyLocal}
  AND s.vigente_hasta >= {hoyLocal}
  AND ((a.extremo_a_id = {tramo.OrigenId} AND a.extremo_b_id = {tramo.DestinoId})
    OR (a.extremo_a_id = {tramo.DestinoId} AND a.extremo_b_id = {tramo.OrigenId}))", cancellationToken);
        if (filas != 1)
        {
            if (transaccion is not null) await transaccion.RollbackAsync(cancellationToken);
            return null;
        }
        var registro = await ConsultaPorQr(_contexto, qrOpaco).SingleAsync(cancellationToken);
        if (transaccion is not null) await transaccion.CommitAsync(cancellationToken);
        return registro;
    }

    public async Task<AbonoRegistroValidacion?> BuscarPorQrAsync(string qrOpaco, CancellationToken cancellationToken = default) =>
        await ConsultaPorQr(_contexto, qrOpaco).SingleOrDefaultAsync(cancellationToken);

    public static IQueryable<AbonoRegistroValidacion> ConsultaPorQr(BerrutiDbContext contexto, string qrOpaco) =>
        from abono in contexto.Abonos.AsNoTracking()
        where abono.QrOpaco == qrOpaco
        join conjunto in contexto.AsignacionesAbonos.AsNoTracking() on abono.AsignacionId equals conjunto.Id
        join paradaA in contexto.Paradas.AsNoTracking() on abono.ExtremoAId equals paradaA.Id
        join paradaB in contexto.Paradas.AsNoTracking() on abono.ExtremoBId equals paradaB.Id
        select new AbonoRegistroValidacion(abono.Id, abono.Orden, abono.ExtremoAId, paradaA.Nombre, abono.ExtremoBId, paradaB.Nombre,
            abono.Iniciales, abono.Saldo, conjunto.VigenteDesde, conjunto.VigenteHasta, conjunto.Suspendida, conjunto.Vigente == true);
}
