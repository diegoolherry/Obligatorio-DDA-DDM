import { useCallback, useEffect, useRef, useState } from 'react';
import {
  ActivityIndicator, Alert, FlatList, Keyboard, KeyboardAvoidingView, Platform, Pressable, Text, View,
} from 'react-native';
import type {
  BusquedaItinerarioRequest, ItinerarioDto, ParadaDto, PoliticaAsiento, TramoItinerarioDto,
} from '../../contracts/itinerary';
import type { IItinerarySearchService } from '../../services/Itinerary/IItinerarySearchService';
import { Banner } from '../ui/Banner';
import { Button } from '../ui/Button';
import { StatusBadge } from '../ui/StatusBadge';
import DateTimePicker, { type DateTimePickerEvent } from '@react-native-community/datetimepicker';
import { apiDateToDate, dateToApiDate, formatDisplayDate } from '../../utils/searchDate';
import type { IAuthenticationService } from '../../services/Authentication/IAuthenticationService';
import type { IntentoPendienteResponseDto } from '../../contracts/purchase';
import type { PurchaseFinalization, PurchaseService } from '../../services/Purchase/PurchaseService';
import { PurchaseFlow } from '../Purchase/PurchaseFlow';

type StopsState =
  | { status: 'loading' }
  | { status: 'error'; message: string }
  | { status: 'ready'; stops: ParadaDto[] };

type SearchState =
  | { status: 'idle' }
  | { status: 'searching' }
  | { status: 'error'; message: string }
  | { status: 'empty' }
  | { status: 'success'; results: ItinerarioDto[] };

const seatText: Record<PoliticaAsiento, string> = {
  sinAsiento: 'sin asiento asignado',
  asignacionAutomatica: 'asignación automática',
};

function todayLocal(): string {
  return dateToApiDate(new Date());
}

// The API sends local wall-clock times; read HH:mm from the text to avoid time-zone shifts.
function hour(value: string): string {
  const match = /T(\d{2}):(\d{2})/.exec(value);
  return match ? `${match[1]}:${match[2]}` : '--:--';
}

function money(value: number): string {
  const [whole, cents] = value.toFixed(2).split('.');
  return `$ ${whole.replace(/\B(?=(\d{3})+(?!\d))/g, '.')},${cents}`;
}

export function purchaseFlowInstanceKey(sessionEpoch: number, selectionRevision: number): string {
  return `${sessionEpoch}:${selectionRevision}`;
}

export function ItinerarySearch({ service, authentication, purchase, sessionEpoch }: {
  service: IItinerarySearchService; authentication: IAuthenticationService; purchase: PurchaseService; sessionEpoch: number;
}) {
  const [stops, setStops] = useState<StopsState>({ status: 'loading' });
  const [originId, setOriginId] = useState<number | undefined>();
  const [destinationId, setDestinationId] = useState<number | undefined>();
  const [date, setDate] = useState(todayLocal);
  const [submitted, setSubmitted] = useState(false);
  const [search, setSearch] = useState<SearchState>({ status: 'idle' });
  const [purchaseItinerary, setPurchaseItinerary] = useState<ItinerarioDto>();
  const [purchaseSessionEpoch, setPurchaseSessionEpoch] = useState(sessionEpoch);
  const [purchaseRevision, setPurchaseRevision] = useState(0);
  const [purchaseVisible, setPurchaseVisible] = useState(true);
  const [pendingPurchase, setPendingPurchase] = useState<{ epoch: number; data: IntentoPendienteResponseDto }>();
  const [pendingMessage, setPendingMessage] = useState('');
  const [cancelingPending, setCancelingPending] = useState(false);
  const [cancelPendingMessage, setCancelPendingMessage] = useState('');
  const [localAttemptId, setLocalAttemptId] = useState<string>();
  const pendingLookup = useRef(0);
  const cancelRequest = useRef(0);
  const sessionEpochRef = useRef(sessionEpoch);
  sessionEpochRef.current = sessionEpoch;
  const lastRequest = useRef<BusquedaItinerarioRequest | undefined>(undefined);
  const active = useRef<AbortController | undefined>(undefined);
  const searchCounter = useRef(0);

  function confirmCancelHiddenAttempt(intentoId: string) {
    if (cancelingPending) return;
    Alert.alert('Cancelar compra', 'La compra pendiente se cerrará y sus asientos se liberarán solo cuando la API confirme la cancelación.', [
      { text: 'Seguir con la compra', style: 'cancel' },
      { text: 'Cancelar compra', style: 'destructive', onPress: () => { void cancelHiddenAttempt(intentoId); } },
    ]);
  }

  async function cancelHiddenAttempt(intentoId: string) {
    const epoch = sessionEpoch;
    const request = ++cancelRequest.current;
    setCancelPendingMessage(''); setCancelingPending(true);
    const result = await purchase.cancelAttempt(intentoId);
    if (sessionEpochRef.current !== epoch || cancelRequest.current !== request) return;
    setCancelingPending(false);
    if (!result.ok) { setCancelPendingMessage(result.message); return; }
    pendingLookup.current += 1;
    setPendingPurchase(undefined);
    setPurchaseItinerary(undefined);
    setPurchaseVisible(true);
    setLocalAttemptId(undefined);
    setCancelPendingMessage('');
  }

  useEffect(() => {
    setPurchaseItinerary(undefined);
    setPurchaseSessionEpoch(sessionEpoch);
    setPurchaseVisible(true);
    setLocalAttemptId(undefined);
    setCancelPendingMessage('');
    setCancelingPending(false);
    pendingLookup.current += 1;
    cancelRequest.current += 1;
  }, [sessionEpoch]);

  // Asks the API for the current passenger's pending attempt. Only the current session is used and
  // an answer that arrives after the session changed is ignored, so one passenger never sees another's attempt.
  const lookupPending = useCallback(() => {
    const lookup = ++pendingLookup.current;
    const lookupEpoch = sessionEpoch;
    setPendingPurchase(undefined);
    setPendingMessage('');
    if (!authentication.getState().authenticated) return;
    void purchase.getPendingAttempt().then(result => {
      if (lookup !== pendingLookup.current || sessionEpochRef.current !== lookupEpoch) return;
      if (!result.ok) { setPendingMessage(result.message); return; }
      if (result.data) {
        setPendingPurchase({ epoch: sessionEpoch, data: result.data });
        setLocalAttemptId(result.data.intento.intentoId);
      }
    });
  }, [authentication, purchase, sessionEpoch]);

  useEffect(() => {
    lookupPending();
    return () => { pendingLookup.current += 1; };
  }, [lookupPending]);

  const loadStops = useCallback(() => {
    const controller = new AbortController();
    setStops({ status: 'loading' });
    void service.getStops(controller.signal).then(result => {
      if (controller.signal.aborted) return;
      setStops(result.ok ? { status: 'ready', stops: result.data } : { status: 'error', message: result.message });
    });
    return controller;
  }, [service]);

  useEffect(() => {
    const controller = loadStops();
    return () => {
      controller.abort();
      active.current?.abort();
    };
  }, [loadStops]);

  const sameStops = originId !== undefined && originId === destinationId;
  const searching = search.status === 'searching';

  function run(request: BusquedaItinerarioRequest) {
    active.current?.abort();
    const controller = new AbortController();
    active.current = controller;
    const id = ++searchCounter.current;
    lastRequest.current = request;
    setSearch({ status: 'searching' });
    Keyboard.dismiss();
    void service.search(request, controller.signal).then(result => {
      if (controller.signal.aborted || id !== searchCounter.current) return;
      if (!result.ok) setSearch({ status: 'error', message: result.message });
      else setSearch(result.data.length === 0 ? { status: 'empty' } : { status: 'success', results: result.data });
    });
  }

  function submit() {
    if (searching) return;
    setSubmitted(true);
    if (originId === undefined || destinationId === undefined || sameStops) return;
    run({ origenId: originId, destinoId: destinationId, fecha: date });
  }

  function retry() {
    if (!searching && lastRequest.current) run({ ...lastRequest.current });
  }

  const header = (
    <View className="mb-2 gap-2">
      <Text className="text-2xl font-bold text-ink-900" accessibilityRole="header">Buscar viaje</Text>
      {stops.status === 'loading' && (
        <View className="min-h-12 flex-row items-center gap-2" accessibilityLiveRegion="polite">
          <ActivityIndicator accessibilityLabel="Cargando paradas" color="#141414" />
          <Text className="text-base text-ink-900">Cargando paradas…</Text>
        </View>
      )}
      {stops.status === 'error' && (
        <Banner kind="error" actionLabel="Reintentar" onAction={() => { loadStops(); }}>{stops.message}</Banner>
      )}
      {stops.status === 'ready' && (
        <>
          <StopChooser label="Origen" stops={stops.stops} selected={originId} onSelect={setOriginId} />
          {submitted && originId === undefined && <FieldError>Elegí una parada de origen.</FieldError>}
          <StopChooser label="Destino" stops={stops.stops} selected={destinationId} onSelect={setDestinationId} />
          {submitted && destinationId === undefined && <FieldError>Elegí una parada de destino.</FieldError>}
          {sameStops && <FieldError>El origen y el destino deben ser distintos.</FieldError>}
          <DateField value={date} onChange={setDate} disabled={searching} />
          <Button label={searching ? 'Buscando…' : 'Buscar'} loading={searching} onPress={submit} />
        </>
      )}
      {searching && (
        <View className="min-h-12 flex-row items-center gap-2" accessibilityLiveRegion="polite">
          <ActivityIndicator accessibilityLabel="Buscando viajes" color="#141414" />
          <Text className="text-base text-ink-900">Buscando viajes…</Text>
        </View>
      )}
      {search.status === 'error' && (
        <Banner kind="error" actionLabel="Reintentar" onAction={retry}>{search.message}</Banner>
      )}
      {search.status === 'empty' && (
        <Text className="text-base text-ink-900" accessibilityLiveRegion="polite">
          No hay viajes para esa fecha y esas paradas. Probá con otra fecha u otras paradas.
        </Text>
      )}
    </View>
  );

  const results = search.status === 'success' ? search.results : [];
  const activePurchaseItinerary = purchaseSessionEpoch === sessionEpoch ? purchaseItinerary : undefined;
  const activePending = pendingPurchase?.epoch === sessionEpoch ? pendingPurchase.data : undefined;
  const pendingHeader = activePending
    ? (
      <View className="gap-3">
        <View className={purchaseVisible ? '' : 'hidden'}>
          <PurchaseFlow key={`pendiente:${sessionEpoch}:${activePending.intento.intentoId}`} itinerary={activePending.intento.itinerario}
            authentication={authentication} service={purchase} pending={activePending}
            onCancel={() => { pendingLookup.current += 1; setPendingPurchase(undefined); setLocalAttemptId(undefined); setPurchaseVisible(true); }}
            onAttemptReady={id => { if (sessionEpochRef.current === sessionEpoch) setLocalAttemptId(id); }}
            onClose={() => setPurchaseVisible(false)} onFinalize={(_reason: PurchaseFinalization) => {
              setPendingPurchase(undefined);
              setLocalAttemptId(undefined);
              setPurchaseVisible(false);
            }} />
        </View>
        {!purchaseVisible && (
          <View className="gap-2">
            <Text className="text-base text-ink-900" accessibilityLiveRegion="polite">Hay una compra pendiente de verificación.</Text>
            <Button label="Volver a la compra pendiente" onPress={() => setPurchaseVisible(true)} />
            <Button label={cancelingPending ? 'Cancelando…' : 'Cancelar compra'} loading={cancelingPending} disabled={cancelingPending} variant="secondary"
              onPress={() => confirmCancelHiddenAttempt(activePending.intento.intentoId)} />
            {cancelPendingMessage !== '' && <Banner kind="error" actionLabel="Reintentar" onAction={() => confirmCancelHiddenAttempt(activePending.intento.intentoId)}>{cancelPendingMessage}</Banner>}
          </View>
        )}
      </View>
    ) : undefined;
  const purchaseHeader = pendingHeader ?? (activePurchaseItinerary
    ? (
      <View className="gap-3">
        <View className={purchaseVisible ? '' : 'hidden'}>
          <PurchaseFlow key={purchaseFlowInstanceKey(sessionEpoch, purchaseRevision)} itinerary={activePurchaseItinerary} authentication={authentication} service={purchase}
            onCancel={() => { setPurchaseItinerary(undefined); setLocalAttemptId(undefined); pendingLookup.current += 1; setPurchaseVisible(true); lookupPending(); }}
            onAttemptReady={id => { if (sessionEpochRef.current === sessionEpoch) setLocalAttemptId(id); }}
            onClose={() => setPurchaseVisible(false)} onFinalize={(_reason: PurchaseFinalization) => {
              setPurchaseItinerary(undefined);
              setLocalAttemptId(undefined);
              setPurchaseVisible(false);
            }} onDiscard={() => {
              // The create may have succeeded without an answer: look the attempt up instead of creating another one.
              setPurchaseItinerary(undefined);
              setLocalAttemptId(undefined);
              setPurchaseVisible(true);
              lookupPending();
            }} />
        </View>
        {!purchaseVisible && (
          <View className="gap-2">
            <Text className="text-base text-ink-900" accessibilityLiveRegion="polite">Hay una compra en curso en esta aplicación.</Text>
            <Button label="Volver a la compra en curso" onPress={() => setPurchaseVisible(true)} />
            {localAttemptId && <Button label={cancelingPending ? 'Cancelando…' : 'Cancelar compra'} loading={cancelingPending} disabled={cancelingPending} variant="secondary"
              onPress={() => confirmCancelHiddenAttempt(localAttemptId)} />}
            {cancelPendingMessage !== '' && <Banner kind="error" actionLabel="Reintentar" onAction={() => localAttemptId && confirmCancelHiddenAttempt(localAttemptId)}>{cancelPendingMessage}</Banner>}
          </View>
        )}
      </View>
    ) : (
      <View className="gap-2">
        {pendingMessage !== '' && <Banner kind="warning" actionLabel="Reintentar" onAction={lookupPending}>{pendingMessage}</Banner>}
        {header}
      </View>
    ));
  return (
    <KeyboardAvoidingView className="flex-1" behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
      <FlatList
          data={activePurchaseItinerary || activePending ? [] : results}
        keyExtractor={(item, index) => `${item.salida}-${item.tramos.map(leg => leg.servicioId).join('-')}-${index}`}
        renderItem={({ item }) => <ItineraryCard itinerary={item} onPurchase={() => {
          if (activePurchaseItinerary) return;
          setPurchaseRevision(revision => revision + 1);
          setPurchaseItinerary(item);
          setPurchaseSessionEpoch(sessionEpoch);
          setPurchaseVisible(true);
        }} />}
        ListHeaderComponent={purchaseHeader}
        contentContainerClassName="gap-4 p-6"
        keyboardShouldPersistTaps="handled"
      />
    </KeyboardAvoidingView>
  );
}

function DateField({ value, onChange, disabled }: { value: string; onChange: (value: string) => void; disabled: boolean }) {
  const [open, setOpen] = useState(false);
  function handleChange(event: DateTimePickerEvent, selected?: Date) {
    setOpen(false);
    if (event.type === 'set' && selected) onChange(dateToApiDate(selected));
  }
  const text = `Fecha: ${formatDisplayDate(value)}`;
  // iOS shows the calendar inline and tapping the already selected day fires no change: the field toggles it and
  // «Listo» closes it. A search in progress hides it so the date cannot change mid-search.
  const visible = open && !disabled;
  return (
    <View className="gap-1">
      <Pressable
        accessibilityRole="button" accessibilityLabel={`${text}. ${visible ? 'Tocá para cerrar el calendario' : 'Tocá para cambiar la fecha'}`}
        accessibilityState={{ disabled, expanded: visible }} disabled={disabled} onPress={() => setOpen(current => !current)}
        className="min-h-12 justify-center rounded-md border-2 border-ink-300 bg-surface-0 px-4 active:bg-surface-100"
      >
        <Text className="text-base text-ink-900">{text}</Text>
      </Pressable>
      {visible && (
        <DateTimePicker
          value={apiDateToDate(value)} mode="date" display={Platform.OS === 'ios' ? 'inline' : 'default'}
          onChange={handleChange}
        />
      )}
      {visible && Platform.OS === 'ios' && <Button label="Listo" variant="secondary" onPress={() => setOpen(false)} />}
    </View>
  );
}

function FieldError({ children }: { children: string }) {
  return (
    <View className="rounded-sm bg-error-100 px-3 py-2" accessibilityLiveRegion="polite">
      <Text className="text-sm text-error-700">{children}</Text>
    </View>
  );
}

function StopChooser({ label, stops, selected, onSelect }: {
  label: string; stops: ParadaDto[]; selected: number | undefined; onSelect: (id: number) => void;
}) {
  return (
    <View className="gap-1" accessibilityRole="radiogroup" accessibilityLabel={label}>
      <Text className="mt-2 text-base font-semibold text-ink-900">{label}</Text>
      <View className="flex-row flex-wrap gap-2">
        {stops.map(stop => {
          const isSelected = stop.id === selected;
          return (
            <Pressable
              key={stop.id} accessibilityRole="radio" accessibilityLabel={`${label}: ${stop.nombre}`}
              accessibilityState={{ selected: isSelected, checked: isSelected }}
              onPress={() => onSelect(stop.id)}
              className={isSelected
                ? 'min-h-12 justify-center rounded-full border-2 border-ink-900 bg-ink-900 px-4 active:opacity-80'
                : 'min-h-12 justify-center rounded-full border-2 border-ink-300 bg-surface-0 px-4 active:bg-surface-100'}
            >
              <Text className={isSelected ? 'text-base font-bold text-surface-0' : 'text-base text-ink-900'}>
                {isSelected ? `✓ ${stop.nombre}` : stop.nombre}
              </Text>
            </Pressable>
          );
        })}
      </View>
    </View>
  );
}

function ItineraryCard({ itinerary, onPurchase }: { itinerary: ItinerarioDto; onPurchase: () => void }) {
  const legs = [...itinerary.tramos].sort((a, b) => a.orden - b.orden);
  const direct = legs.length === 1;
  return (
    <View className="gap-2 rounded-lg border border-border-200 bg-surface-0 p-4">
      <View className="flex-row items-center justify-between gap-2">
        <StatusBadge kind={direct ? 'success' : 'accent'} label={direct ? 'Directo' : `${legs.length} tramos`} />
        <Text className="text-lg font-bold text-ink-900">{money(itinerary.precioTotal)}{itinerary.precioEstimado ? ' (Precio estimado)' : ''}</Text>
      </View>
      <Text className="text-xl font-bold text-ink-900">
        {hour(itinerary.salida)}{itinerary.salidaEstimada ? ' (Hora estimada)' : ''} → {hour(itinerary.llegada)}{itinerary.llegadaEstimada ? ' (Hora estimada)' : ''}
      </Text>
      {legs.map((leg, index) => (
        <View key={`${leg.servicioId}-${leg.tramoId}-${leg.orden}`}>
          {index > 0 && itinerary.transbordo && (
            <Text className="my-1 rounded-md bg-surface-50 px-3 py-2 text-sm text-ink-900">
              Transbordo en {itinerary.transbordo.parada.nombre}: {itinerary.transbordo.minutos} min de espera
            </Text>
          )}
          <Leg leg={leg} />
        </View>
      ))}
      <Button label="Comprar este viaje" onPress={onPurchase} />
    </View>
  );
}

function Leg({ leg }: { leg: TramoItinerarioDto }) {
  return (
    <View className="gap-1 py-1">
      <Text className="text-base font-semibold text-ink-900">{leg.orden}. {leg.origen.nombre} → {leg.destino.nombre}</Text>
      <Text className="text-base text-ink-700">Sale {hour(leg.salida)}{leg.salidaEstimada ? ' (Hora estimada)' : ''} · Llega {hour(leg.llegada)}{leg.llegadaEstimada ? ' (Hora estimada)' : ''} · {money(leg.importe)}{leg.precioEstimado ? ' (Precio estimado)' : ''}</Text>
      <Text className="text-base text-ink-700">Asiento: {seatText[leg.politicaAsiento]}</Text>
    </View>
  );
}
