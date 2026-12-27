import { Alert, Linking, Text, View } from 'react-native';
import { useEffect, useRef, useState } from 'react';
import type { IAuthenticationService } from '../../services/Authentication/IAuthenticationService';
import { buildSeatSelection, canFinishPurchase, departedMessage } from '../../services/Purchase/PurchaseService';
import type { PurchaseFinalization, PurchaseService } from '../../services/Purchase/PurchaseService';
import { newIdValidacion as newCreationKey } from '../../services/TicketValidation/TicketValidationFlow';
import type {
  CompraConfirmadaResponseDto, CotizarCompraResponseDto, IniciarIntentoCompraResponseDto, IntentoPendienteResponseDto, PagoResponseDto,
  SeleccionTramoCompraDto,
} from '../../contracts/purchase';
import type { ItinerarioDto } from '../../contracts/itinerary';
import { Banner } from '../ui/Banner';
import { Button } from '../ui/Button';
import { SeatPicker } from './SeatPicker';
import type { SeatPlanLoad } from './SeatPicker';

// seatConflict (FIN-030): the API rejected the chosen seats (409); the plan is reloaded and every leg confirmed again.
type FlowState = 'idle' | 'seatConflict' | 'creatingAttempt' | 'loadingQuote' | 'consent' | 'startingPayment' | 'pending'
  | 'unknown' | 'syncing' | 'rejected' | 'refundPending' | 'refunded' | 'confirmed' | 'expired'
  | 'uncertainCreate' | 'canceling' | 'error';

// The API sends local wall-clock times; read HH:mm from the text to avoid time-zone shifts.
const hour = (value: string) => /T(\d{2}):(\d{2})/.exec(value)?.slice(1, 3).join(':') ?? '--:--';
const money = (value: number) => new Intl.NumberFormat('es-UY', { style: 'currency', currency: 'UYU' }).format(value);
const safeCheckoutUrl = (value: string | null | undefined): string | undefined => {
  try {
    if (!value) return undefined;
    const url = new URL(value);
    return url.protocol === 'https:' && !url.username && !url.password ? url.toString() : undefined;
  } catch { return undefined; }
};
// FIN-047: a payment marked by the API as departed keeps cancel and verify, never the checkout or a retry.
const departedBy = (payment: PagoResponseDto | null | undefined) =>
  payment?.servicioSalido ? { message: departedMessage, mayHavePayment: true } : undefined;
const deadline = (value: string) => {
  const date = new Date(value);
  return Number.isFinite(date.getTime())
    ? new Intl.DateTimeFormat('es-UY', { dateStyle: 'short', timeStyle: 'short' }).format(date)
    : 'no disponible';
};

export function PurchaseFlow({ itinerary, authentication, service, onClose, onFinalize, pending, onDiscard, onAttemptReady, onCancel }: {
  itinerary: ItinerarioDto; authentication: IAuthenticationService; service: PurchaseService; onClose: () => void;
  onFinalize: (reason: PurchaseFinalization) => void; onCancel?: () => void; onAttemptReady?: (id: string) => void;
  // Attempt recovered from the API for the current session: the flow resumes it instead of creating another one.
  pending?: IntentoPendienteResponseDto;
  // Leaves a dead end (uncertain create or error without attempt) and goes back to the results list.
  onDiscard?: () => void;
}) {
  const [state, setState] = useState<FlowState>('idle');
  const [attempt, setAttempt] = useState<IniciarIntentoCompraResponseDto | undefined>(pending?.intento);
  const [quote, setQuote] = useState<CotizarCompraResponseDto>();
  const [payment, setPayment] = useState<PagoResponseDto | undefined>(pending?.pago ?? undefined);
  const [purchase, setPurchase] = useState<CompraConfirmadaResponseDto>();
  const [message, setMessage] = useState('');
  // FIN-030: only legs with automatic assignment take a seat; each leg is chosen independently (transfers too).
  const seatLegs = [...itinerary.tramos].filter(leg => leg.politicaAsiento === 'asignacionAutomatica').sort((a, b) => a.orden - b.orden);
  const [seatPlans, setSeatPlans] = useState<Record<number, SeatPlanLoad>>({});
  const [chosenSeats, setChosenSeats] = useState<Record<number, number | undefined>>({});
  const [confirmedLegs, setConfirmedLegs] = useState<Record<number, boolean>>({});
  // Request kept only while its create is ambiguous: retrying it with the same key never creates a second hold.
  const [creation, setCreation] = useState<{ key: string; tramos: SeleccionTramoCompraDto[] }>();
  // FIN-047: once the service departed nothing that reserves, quotes or pays again is offered. A payment may still
  // exist after the payment start (or the cancellation) was refused, so it stays verifiable.
  const [departed, setDeparted] = useState<{ message: string; mayHavePayment: boolean } | undefined>(() => departedBy(pending?.pago));
  const noticeIfDeparted = (next: PagoResponseDto) => setDeparted(current => departedBy(next) ?? current);
  const mustConfirmSeats = state === 'seatConflict';
  const choosingSeats = !departed && !pending && !attempt && seatLegs.length > 0 && (state === 'idle' || state === 'seatConflict' || state === 'error');
  const seatsBlocked = seatLegs.some(leg => {
    const load = seatPlans[leg.orden];
    // Like the Web, any failed plan blocks the start until it is retried: the seat cannot be validated without it.
    return !load || load.state !== 'ready' || (mustConfirmSeats && !confirmedLegs[leg.orden]);
  });
  const busy = state === 'creatingAttempt' || state === 'loadingQuote' || state === 'startingPayment' || state === 'syncing' || state === 'canceling';
  const holdUntil = attempt?.holdVenceEn ?? quote?.holdVenceEn;
  const expired = holdUntil !== undefined && new Date(holdUntil).getTime() <= Date.now();
  const link = safeCheckoutUrl(payment?.checkoutUrl);
  const canFinalize = canFinishPurchase(state, holdUntil, payment?.estado, Date.now());

  useEffect(() => {
    if (!pending) return;
    // Resume the recovered attempt: verify non-terminal payments, show refund follow-up, or ask the price again.
    const paid = pending.pago;
    if (!paid) { void loadQuote(pending.intento.intentoId); return; }
    if (paid.estado === 'rechazado') { setState('rejected'); return; }
    if (paid.estado === 'devuelto') { setState('refunded'); return; }
    void syncPayment();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  useEffect(() => {
    // A new purchase loads the seat plan of each leg that takes a seat; a recovered attempt already holds its seats.
    if (!pending && seatLegs.length > 0) void loadSeats();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  // Returns whether every requested plan loaded; read-only, it never reserves a seat.
  async function loadSeats(legs = seatLegs): Promise<boolean> {
    setSeatPlans(current => {
      const next = { ...current };
      for (const leg of legs) next[leg.orden] = { state: 'loading' };
      return next;
    });
    const results = await Promise.all(legs.map(async leg => ({ orden: leg.orden, result: await service.getSeatAvailability(leg.servicioId) })));
    setSeatPlans(current => {
      const next = { ...current };
      for (const { orden, result } of results) {
        next[orden] = result.ok ? { state: 'ready', plan: result.data }
          : { state: 'error', message: result.message, noPlan: result.status === 409 || result.status === 404, offline: result.kind === 'unknown' };
      }
      return next;
    });
    return results.every(({ result }) => result.ok);
  }

  function chooseSeat(orden: number, seat: number | undefined) {
    setChosenSeats(current => ({ ...current, [orden]: seat }));
    setConfirmedLegs(current => ({ ...current, [orden]: true }));
  }

  // Render-time `busy` can be stale for two quick taps; the ref closes that gap so only one create is in flight.
  const creating = useRef(false);

  async function createAttempt() {
    if (creating.current || busy || attempt || state === 'uncertainCreate' || (seatLegs.length > 0 && seatsBlocked)) return;
    if (!authentication.getState().authenticated) { setState('error'); setMessage('Ingrese con tu cuenta de pasajero antes de iniciar la compra.'); return; }
    const request = { key: newCreationKey(), tramos: buildSeatSelection(itinerary.tramos, chosenSeats) };
    setCreation(request);
    await submitCreation(request);
  }

  // Only after an ambiguous create: repeats the identical request with the same key (the API returns the stored attempt).
  async function retryCreation() {
    if (creating.current || !creation || state !== 'uncertainCreate') return;
    if (!authentication.getState().authenticated) { setMessage('Ingrese con tu cuenta de pasajero antes de reintentar.'); return; }
    await submitCreation(creation, true);
  }

  async function submitCreation(request: { key: string; tramos: SeleccionTramoCompraDto[] }, retry = false) {
    creating.current = true;
    setMessage(''); setState('creatingAttempt');
    let result: Awaited<ReturnType<PurchaseService['createAttempt']>>;
    try { result = await service.createAttempt(request.tramos, request.key); }
    catch { result = { ok: false, kind: 'ambiguous', message: 'No se pudo confirmar la creación del intento. No vuelva a crearlo automáticamente.' }; }
    finally { creating.current = false; }
    if (!result.ok) {
      if (result.kind === 'ambiguous') { setState('uncertainCreate'); setMessage(result.message); return; }
      if (result.kind === 'departed') {
        setCreation(undefined); setDeparted({ message: result.message, mayHavePayment: false }); setState('error'); return;
      }
      // A retry that fails for another reason does not prove the first create failed: keep the same request and key.
      if (retry && result.kind === 'error') { setState('uncertainCreate'); setMessage(`${result.message} El intento original sigue sin confirmar.`); return; }
      setCreation(undefined);
      if (result.kind === 'conflict' && seatLegs.length === 0) {
        // No leg takes a chosen seat: nothing to pick again, so it is an ordinary error (as before FIN-030).
        setState('error'); setMessage('El itinerario ya no está disponible. Volvé a los resultados y elegí otro viaje.'); return;
      }
      if (result.kind === 'conflict') {
        setChosenSeats({}); setConfirmedLegs({}); setState('seatConflict'); setMessage(result.message);
        if (!(await loadSeats())) setMessage(`${result.message} La disponibilidad no se pudo actualizar.`);
        return;
      }
      setState('error'); setMessage(result.message); return;
    }
    setCreation(undefined);
    setAttempt(result.data);
    onAttemptReady?.(result.data.intentoId);
    setState('idle');
    await loadQuote(result.data.intentoId);
  }

  async function loadQuote(id = attempt?.intentoId) {
    if (!id || (busy && state !== 'creatingAttempt')) return;
    setMessage(''); setState('loadingQuote');
    const result = await service.getQuote(id);
    if (!result.ok && result.kind === 'departed') { setDeparted({ message: result.message, mayHavePayment: false }); setState('error'); return; }
    if (!result.ok) { setState(result.kind === 'unknown' ? 'unknown' : 'error'); setMessage(result.message); return; }
    setQuote(result.data);
    if (new Date(result.data.holdVenceEn).getTime() <= Date.now()) {
      setState('expired'); setMessage('El hold original venció y no se puede extender.');
    } else setState('consent');
  }

  async function acceptQuote() {
    if (!attempt || !quote || busy) return;
    if (new Date(quote.holdVenceEn).getTime() <= Date.now()) {
      setState('expired'); setMessage('El hold original venció y no se puede extender.'); return;
    }
    setMessage(''); setState('startingPayment');
    const result = await service.startPayment(attempt.intentoId, quote.huellaCotizacion);
    if (result.kind === 'quoteChanged') {
      setQuote(result.quote); setState('consent'); setMessage('El precio cambió. Revise y aceptá nuevamente la cotización vigente.'); return;
    }
    if (result.kind === 'unknown') { setState('unknown'); setMessage(result.message); return; }
    if (result.kind === 'departed') { setDeparted({ message: result.message, mayHavePayment: true }); setState('error'); return; }
    if (result.kind === 'error') { setState('error'); setMessage(result.message); return; }
    setPayment(result.payment);
    noticeIfDeparted(result.payment);
    if (result.payment.estado === 'rechazado') setState('rejected');
    else setState('pending');
  }

  async function syncPayment() {
    if (!attempt || busy) return;
    const previousState = state;
    setMessage(''); setState('syncing');
    const result = await service.syncPayment(attempt.intentoId);
    if (!result.ok) {
      setState(result.kind === 'unknown' ? 'unknown' : departed && previousState === 'error' ? 'error' : 'pending');
      setMessage(result.message); return;
    }
    const paymentResult = result.data.pago;
    if (paymentResult.intentoId !== attempt.intentoId) {
      setState('unknown'); setMessage('La respuesta no corresponde al intento actual. Verifique el mismo intento.'); return;
    }
    setPayment(paymentResult);
    noticeIfDeparted(paymentResult);
    if (paymentResult.estado === 'aprobado') {
      const confirmed = result.data.compra;
      const tickets = confirmed?.tickets ?? [];
      const qrCount = new Set(tickets.map(ticket => ticket.qrOpaco)).size;
      if (confirmed && confirmed.intentoId === attempt.intentoId && confirmed.pagoId === paymentResult.pagoId
        && tickets.length === itinerary.tramos.length && qrCount === tickets.length) {
        setPurchase(confirmed); setState('confirmed'); return;
      }
      setPurchase(undefined); setState('unknown');
      setMessage('La API no devolvió una compra y todos sus tickets para confirmar el resultado. Verifique el mismo intento.'); return;
    }
    setPurchase(undefined);
    switch (paymentResult.estado) {
      case 'rechazado': setState('rejected'); break;
      case 'devolucionPendiente': setState('refundPending'); break;
      case 'devuelto': setState('refunded'); break;
      default: setState('pending');
    }
  }

  function requestCancellation() {
    if (!attempt || busy) return;
    Alert.alert('Cancelar compra', 'Se cancelará el intento y se liberarán los asientos solo cuando la API confirme la cancelación.', [
      { text: 'Seguir con la compra', style: 'cancel' },
      { text: 'Cancelar compra', style: 'destructive', onPress: () => { void cancelAttempt(); } },
    ]);
  }

  async function cancelAttempt() {
    if (!attempt || busy) return;
    const previousState = state;
    setMessage(''); setState('canceling');
    const result = await service.cancelAttempt(attempt.intentoId);
    if (!result.ok) {
      if (result.status === 409) setDeparted(current => current && { ...current, mayHavePayment: true });
      setState(previousState); setMessage(result.message); return;
    }
    onCancel?.();
    if (!onCancel) onFinalize('expired');
  }

  async function openCheckout(url: string) {
    const safe = safeCheckoutUrl(url);
    if (!safe) { setMessage('La API no devolvió una dirección HTTPS de checkout válida.'); return; }
    try { await Linking.openURL(safe); }
    catch { setMessage('No se pudo abrir el checkout externo. Vuelva a intentar abrirlo o verifique el mismo pago.'); }
  }

  const currentQuote = quote?.cotizacionActual;
  return (
    <View className="gap-3 rounded-lg border border-primary-300 bg-surface-0 p-4">
      <Text className="text-lg font-bold text-ink-900">Compra TEST</Text>
      <Text className="text-sm text-ink-700">Pago de prueba. No ingreses datos de tarjeta en esta aplicación.</Text>
      {attempt && <Text className="text-sm text-ink-700">Intento {attempt.intentoId}. Hold original hasta {deadline(attempt.holdVenceEn)}; consultar no lo extiende.</Text>}
      {choosingSeats && (
        <View className="gap-2">
          <Text className="text-base font-semibold text-ink-900">Asientos (opcional)</Text>
          {state === 'seatConflict' && <Banner kind="warning" title="La disponibilidad cambió">{message}</Banner>}
          {seatLegs.map(leg => (
            <SeatPicker
              key={`${leg.orden}-${leg.servicioId}`}
              title={`Tramo ${leg.orden}: ${leg.origen.nombre} a ${leg.destino.nombre}`}
              load={seatPlans[leg.orden] ?? { state: 'loading' }} chosen={chosenSeats[leg.orden]}
              mustConfirm={mustConfirmSeats} confirmed={confirmedLegs[leg.orden] === true} disabled={busy}
              onChoose={seat => chooseSeat(leg.orden, seat)} onRetry={() => void loadSeats([leg])}
            />
          ))}
        </View>
      )}
      {!departed && ((state === 'idle' && !pending) || (state === 'error' && !attempt) || state === 'seatConflict') && (
        <Button label={state === 'seatConflict' ? 'Reintentar compra con esta selección' : 'Iniciar compra'} disabled={busy || (seatLegs.length > 0 && seatsBlocked)} onPress={() => void createAttempt()} />
      )}
      {state === 'creatingAttempt' && <Button label="Creando intento…" loading onPress={() => {}} />}
      {state === 'loadingQuote' && <Text accessibilityLiveRegion="polite" className="text-base text-ink-900">Consultando el precio vigente…</Text>}
      {currentQuote && (state === 'consent' || state === 'rejected' || state === 'expired') && (
        <View className="gap-2">
          <Text className="text-base font-semibold text-ink-900">Cotización vigente</Text>
          {currentQuote.tramos.slice().sort((a, b) => a.orden - b.orden).map(leg => (
            <Text key={`${leg.orden}-${leg.servicioId}`} className="text-base text-ink-900">
              Tramo {leg.orden}: {leg.origen.nombre} a {leg.destino.nombre} · {money(leg.importe)}{leg.precioEstimado ? ' (Precio estimado)' : ''} · sale {hour(leg.salida)}{leg.salidaEstimada ? ' (Hora estimada)' : ''} · llega {hour(leg.llegada)}{leg.llegadaEstimada ? ' (Hora estimada)' : ''} · {leg.politicaAsiento === 'sinAsiento' ? 'sin asiento' : chosenSeats[leg.orden] !== undefined ? `asiento ${chosenSeats[leg.orden]} elegido` : pending ? 'con asiento' : 'asiento automático'}
            </Text>
          ))}
          <Text className="text-lg font-bold text-ink-900">Total: {money(currentQuote.precioTotal)}{currentQuote.precioEstimado ? ' (Precio estimado)' : ''}</Text>
          {quote?.cambioPrecio && <Banner kind="warning">El precio cambió desde la reserva. Revise el valor vigente antes de continuar.</Banner>}
          {expired ? <Banner kind="error">El hold original venció. No se puede extender.</Banner>
            : state === 'rejected'
              ? !departed && <Button label="Revisar precio y reintentar" disabled={busy} onPress={() => void loadQuote()} />
              : <Button label="Acepto el precio y continuar" disabled={state !== 'consent'} onPress={() => void acceptQuote()} />}
        </View>
      )}
      {state === 'startingPayment' && <Text accessibilityLiveRegion="polite" className="text-base text-ink-900">Iniciando el pago…</Text>}
      {(state === 'pending' || state === 'unknown') && (
        <View className="gap-2">
          <Banner kind="warning" children={`${state === 'unknown' ? 'No se pudo confirmar el inicio o el estado del pago.' : 'El pago sigue pendiente de confirmación.'} Vuelva a esta aplicación y verifique el mismo intento; no se creará otro pago.`} />
          {link && !departed && <Button label="Abrir checkout TEST" variant="secondary" onPress={() => void openCheckout(link)} />}
          <Button label={busy ? 'Verificando…' : 'Verificar pago'} loading={busy} onPress={() => void syncPayment()} />
        </View>
      )}
      {state === 'syncing' && <Text accessibilityLiveRegion="polite" className="text-base text-ink-900">Verificando el pago con la API…</Text>}
      {state === 'canceling' && <Text accessibilityLiveRegion="polite" className="text-base text-ink-900">Confirmando la cancelación…</Text>}
      {state === 'rejected' && (
        <View className="gap-2">
          <Banner kind="error">{departed ? 'El pago fue rechazado; no se emitieron tickets.' : 'El pago fue rechazado; no se emitieron tickets. Puede reintentar solo dentro del hold original.'}</Banner>
          {!departed && <Button label="Revisar cotización para reintentar" disabled={expired || busy} onPress={() => void loadQuote()} />}
        </View>
      )}
      {state === 'refundPending' && <Banner kind="warning">La aprobación requiere una devolución pendiente; todavía no se confirmó la compra ni se emitieron tickets.</Banner>}
      {state === 'refundPending' && <Button label="Verificar devolución" disabled={busy} onPress={() => void syncPayment()} />}
      {state === 'refunded' && <Banner kind="info">La devolución fue confirmada por la API. No se emitieron tickets.</Banner>}
      {state === 'confirmed' && purchase && (
        <View className="gap-2" accessibilityLiveRegion="polite">
          <Banner kind="success" title="Compra confirmada" children={`Compra ${purchase.compraId} · ${purchase.tickets.length} tickets emitidos · ${money(purchase.importeTotal)}.`} />
          {purchase.tickets.slice().sort((a, b) => a.orden - b.orden).map(ticket => (
            <Text key={ticket.ticketId} className="text-sm text-ink-900">Tramo {ticket.orden}: {ticket.origenNombre} a {ticket.destinoNombre} · ticket {ticket.ticketId} · asiento {ticket.numeroAsiento ?? 'sin asiento'}</Text>
          ))}
        </View>
      )}
      {departed && !['confirmed', 'refundPending', 'refunded'].includes(state) && <Banner kind="error">{departed.message}</Banner>}
      {departed?.mayHavePayment && state === 'error' && attempt && <Button label="Verificar pago" disabled={busy} onPress={() => void syncPayment()} />}
      {(state === 'uncertainCreate' || (state === 'error' && !departed)) && <Banner kind="error">{message || 'No se pudo completar la operación.'}</Banner>}
      {state === 'uncertainCreate' && <Banner kind="warning">No vuelva a crear otro intento automáticamente.</Banner>}
      {state === 'uncertainCreate' && creation && (
        <View className="gap-1">
          <Text className="text-sm text-ink-700">Reintentar repite la misma solicitud: si el intento ya se creó, la API lo devuelve sin retener otro asiento.</Text>
          <Button label="Reintentar la misma solicitud" onPress={() => void retryCreation()} />
        </View>
      )}
      {message && (state !== 'error' || departed) && state !== 'uncertainCreate' && state !== 'seatConflict' && <Text accessibilityLiveRegion="polite" className="text-sm text-error-700">{message}</Text>}
      {state === 'error' && attempt && !departed && <Button label="Reintentar consulta de precio" disabled={busy} onPress={() => void loadQuote()} />}
      {(state === 'uncertainCreate' || (state === 'error' && !attempt)) && onDiscard && (
        <Button label={departed ? 'Buscar otro viaje' : 'Volver a los resultados'} variant="secondary" onPress={onDiscard} />
      )}
      {canFinalize ? (
        <Button label={state === 'confirmed' ? 'Finalizar compra y buscar otro viaje' : state === 'refunded' ? 'Cerrar devolución y buscar otro viaje' : 'Cerrar intento y elegir otro viaje'} variant="secondary" disabled={busy} onPress={() => {
          if (!canFinishPurchase(state, holdUntil, payment?.estado, Date.now())) return;
          const reason: PurchaseFinalization = state === 'confirmed' ? 'confirmed' : state === 'refunded' ? 'refunded' : 'expired';
          onFinalize(reason);
        }} />
      ) : !(departed && !attempt) && <Button label="Volver a itinerarios" variant="secondary" disabled={busy} onPress={onClose} />}
      {attempt && !['confirmed', 'refundPending', 'refunded', 'canceling'].includes(state) && (
        <Button label={departed ? 'Cancelar compra y buscar otro viaje' : 'Cancelar compra'} variant="secondary" disabled={busy} onPress={requestCancellation} />
      )}
    </View>
  );
}
