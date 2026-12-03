using API_Berruti.Data;
using System.Data;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;

namespace API_Berruti.Repositories.Operational;

public sealed class ValidacionesProcesadasRepository : IValidacionesProcesadasRepository
{
    private const int ClaveDuplicada = 1062;
    private const int Intentos = 3;

    // READ COMMITTED: con el REPEATABLE READ por defecto de InnoDB la primera lectura de la transacción fija una instantánea;
    // si el UPDATE condicional del efecto no afecta filas porque otro escaneo agotó el saldo (o consumió el ticket) y
    // confirmó después, la lectura posterior de la misma transacción seguiría viendo el estado viejo y no encontraría motivo
    // de rechazo. Con READ COMMITTED cada sentencia lee lo último confirmado y el motivo del rechazo es el real.
    public const IsolationLevel NivelDeAislamiento = IsolationLevel.ReadCommitted;

    private readonly BerrutiDbContext _contexto;

    public ValidacionesProcesadasRepository(BerrutiDbContext contexto)
    {
        _contexto = contexto;
    }

    // Una transacción: INSERT de la clave (respuesta vacía) → efecto → UPDATE de la respuesta → COMMIT. La clave primaria
    // serializa las solicitudes con la misma clave: la segunda espera en su INSERT el COMMIT o ROLLBACK de la primera.
    // Si la primera confirma, la segunda recibe «clave duplicada» (1062), abandona su transacción sin ningún efecto y lee la
    // fila guardada; si la primera falla y revierte, la segunda inserta y ejecuta el efecto ella misma. Así el efecto ocurre
    // exactamente una vez y todas las respuestas son la guardada. Los repositorios del efecto participan de esta misma
    // transacción (mismo DbContext) y no abren ni cierran la suya.
    public async Task<ValidacionProcesada> EjecutarAsync(
        string idValidacion,
        string cobradorId,
        DateTime ahoraUtc,
        Func<CancellationToken, Task<string>> procesar,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(procesar);
        if (_contexto.Database.CurrentTransaction is not null)
            throw new InvalidOperationException("La validación idempotente necesita abrir su propia transacción.");

        for (var intento = 0; intento < Intentos; intento++)
        {
            await using var transaccion = await _contexto.Database.BeginTransactionAsync(NivelDeAislamiento, cancellationToken);
            try
            {
                await _contexto.Database.ExecuteSqlInterpolatedAsync($@"
INSERT INTO validacion_procesada (id_validacion, cobrador_id, creada_utc, respuesta_json)
VALUES ({idValidacion}, {cobradorId}, {ahoraUtc}, {string.Empty})", cancellationToken);
            }
            catch (Exception error) when (EsClaveDuplicada(error))
            {
                await transaccion.RollbackAsync(cancellationToken);
                var guardada = await _contexto.ValidacionesProcesadas.AsNoTracking()
                    .Where(v => v.IdValidacion == idValidacion)
                    .Select(v => new ValidacionProcesada(true, v.CobradorId, v.RespuestaJson))
                    .FirstOrDefaultAsync(cancellationToken);
                if (guardada is not null) return guardada;
                continue; // la fila ya no está (la otra transacción revirtió): se reintenta desde el principio
            }

            var json = await procesar(cancellationToken);
            var filas = await _contexto.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE validacion_procesada SET respuesta_json = {json} WHERE id_validacion = {idValidacion}", cancellationToken);
            if (filas != 1) throw new InvalidOperationException("No se pudo guardar la respuesta de la validación.");
            await transaccion.CommitAsync(cancellationToken);
            return new ValidacionProcesada(false, cobradorId, json);
        }
        throw new InvalidOperationException("No se pudo registrar la validación idempotente.");
    }

    // Busca el MySqlException 1062 en la cadena de excepciones internas.
    public static bool EsClaveDuplicada(Exception error)
    {
        for (var e = error; e is not null; e = e.InnerException)
            if (e is MySqlException { Number: ClaveDuplicada }) return true;
        return false;
    }
}
