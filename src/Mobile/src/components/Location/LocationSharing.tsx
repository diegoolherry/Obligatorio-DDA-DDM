import { useCallback, useEffect, useRef, useState } from 'react';
import { ActivityIndicator, AppState, Text, View } from 'react-native';
import { Accuracy, watchPositionAsync } from 'expo-location';
import type { LocationSubscription } from 'expo-location';
import type { LocationFailure, PublicacionPosicionResponse } from '../../contracts/location';
import { useServicePages } from '../../hooks/useServicePages';
import { useForegroundLocationPermission } from '../../hooks/useForegroundLocationPermission';
import type { IAuthenticationService } from '../../services/Authentication/IAuthenticationService';
import type { ILocationService } from '../../services/Location/ILocationService';
import { formatUruguayDateTime, localHour } from '../../services/Location/locationFormat';
import { Action, ListWithDetail, MoreServices, Notice, ServiceChooser, ServiceDetailScreen, parts } from './LocationParts';

const defaultPeriodSeconds = 30;

interface Sample { latitude: number; longitude: number; accuracy: number | null }
interface Publication { response: PublicacionPosicionResponse; accuracy: number | null }
interface Problem { failure: LocationFailure | 'reading'; message: string }

// After these failures sharing cannot continue by itself: the user has to act.
const stopsSharing: readonly string[] = ['unauthenticated', 'forbidden', 'notFound', 'invalid'];

function periodicityText(publication: Publication): string {
  const { cumplePeriodicidad, intervaloSegundos, periodicidadSegundos } = publication.response;
  if (cumplePeriodicidad === null) return 'Primera publicación del servicio: todavía no hay intervalo para comparar.';
  const interval = intervaloSegundos === null ? '' : ` (intervalo ${intervaloSegundos.toFixed(1)} s, periodicidad ${periodicidadSegundos} s)`;
  return cumplePeriodicidad ? `Cumple la periodicidad${interval}.` : `No cumple la periodicidad${interval}.`;
}

export function LocationSharing({ session, service }: {
  session: Pick<IAuthenticationService, 'getState' | 'getRol'>;
  service: ILocationService;
}) {
  const authenticated = session.getState().authenticated;
  const isCollector = session.getRol() === 'cobrador';
  const allowed = authenticated && isCollector;
  const permission = useForegroundLocationPermission();
  const [selectedId, setSelectedId] = useState<string | undefined>();
  const [detailOpen, setDetailOpen] = useState(false);
  const [sharing, setSharing] = useState(false);
  const [publishing, setPublishing] = useState(false);
  const [last, setLast] = useState<Publication | undefined>();
  const [problem, setProblem] = useState<Problem | undefined>();
  const [notice, setNotice] = useState<string | undefined>();
  const periodSeconds = useRef(defaultPeriodSeconds);
  const lastAttemptAt = useRef(0);
  const inFlight = useRef(false);
  const latest = useRef<Sample | undefined>(undefined);
  const mounted = useRef(true);

  useEffect(() => {
    mounted.current = true;
    return () => { mounted.current = false; };
  }, []);

  const listPage = useCallback((page: number, size: number) => service.listCollectorServices(page, size), [service]);
  const { services, more, reload, loadMore } = useServicePages(listPage, allowed);

  const publish = useCallback(async (sample: Sample) => {
    if (!selectedId || inFlight.current) return;
    inFlight.current = true;
    lastAttemptAt.current = Date.now();
    setPublishing(true);
    const result = await service.publishPosition(selectedId, sample.latitude, sample.longitude);
    inFlight.current = false;
    if (!mounted.current) return;
    setPublishing(false);
    if (result.ok) {
      // The API decides the cadence: use the value of the last response.
      periodSeconds.current = result.data.periodicidadSegundos;
      setLast({ response: result.data, accuracy: sample.accuracy });
      setProblem(undefined);
    } else {
      setProblem({ failure: result.failure, message: result.message });
      if (stopsSharing.includes(result.failure)) setSharing(false);
    }
  }, [service, selectedId]);

  // The only place that opens the location subscription; cleanup removes it on stop,
  // unmount, permission loss and background.
  useEffect(() => {
    if (!sharing || permission.state !== 'granted') return undefined;
    let active = true;
    let subscription: LocationSubscription | undefined;
    watchPositionAsync(
      { accuracy: Accuracy.High, distanceInterval: 0, timeInterval: 5000 },
      position => {
        if (!active) return; // an event after cleanup must not publish
        const sample: Sample = {
          latitude: position.coords.latitude, longitude: position.coords.longitude, accuracy: position.coords.accuracy,
        };
        latest.current = sample;
        // At most one publication per period; failed attempts also wait for the next period.
        if (Date.now() - lastAttemptAt.current >= periodSeconds.current * 1000) void publish(sample);
      },
      () => { if (active) setProblem({ failure: 'reading', message: 'No se pudo leer la ubicación del teléfono.' }); },
    ).then(created => {
      if (active) subscription = created;
      else created.remove();
    }).catch(() => {
      if (!active) return;
      setProblem({ failure: 'reading', message: 'No se pudo iniciar la lectura de ubicación. Revisá que la ubicación esté activada.' });
      setSharing(false);
    });
    return () => {
      active = false;
      subscription?.remove();
    };
  }, [sharing, permission.state, publish]);

  // The screen stays mounted across tabs: stop sharing when the collector session ends.
  useEffect(() => {
    if (!allowed) setSharing(false);
  }, [allowed]);

  useEffect(() => {
    if (!sharing) return undefined;
    const subscription = AppState.addEventListener('change', next => {
      if (next === 'background') {
        setSharing(false);
        setNotice('Se detuvo el envío porque la app pasó a segundo plano. Volvé a tocar «Compartir» para continuar.');
      }
    });
    return () => subscription.remove();
  }, [sharing]);

  useEffect(() => {
    if (sharing && (permission.state === 'askable' || permission.state === 'blocked')) {
      setSharing(false);
      setNotice('Se detuvo el envío: el permiso de ubicación ya no está concedido.');
    }
  }, [sharing, permission.state]);

  function openService(serviceId: string) {
    setSelectedId(serviceId);
    setDetailOpen(true);
  }

  async function start() {
    if (!selectedId || sharing) return;
    // Re-check right before the action: the user may have changed it in Ajustes.
    if (!(await permission.recheck())) return;
    setProblem(undefined);
    setNotice(undefined);
    setSharing(true);
  }

  function stop() {
    setSharing(false);
    setNotice('Envío detenido. La última posición enviada sigue guardada hasta que otra la reemplace.');
  }

  function retry() {
    if (publishing || inFlight.current) return;
    if (!latest.current) {
      setNotice('Todavía no hay una lectura de ubicación; esperá unos segundos.');
      return;
    }
    // Manual retry still respects the at-most-once-per-period rule.
    const remaining = Math.ceil((lastAttemptAt.current + periodSeconds.current * 1000 - Date.now()) / 1000);
    if (remaining > 0) {
      setNotice(`Se reintenta como máximo una vez cada ${periodSeconds.current} s: esperá ${remaining} s.`);
      return;
    }
    setNotice(undefined);
    void publish(latest.current);
  }

  if (!authenticated) {
    return (
      <View className={parts.container}>
        <Text className={parts.title} accessibilityRole="header">Compartir ubicación</Text>
        <Notice kind="warning">Ingresá como cobrador en la pestaña «Ingreso» para compartir la ubicación.</Notice>
      </View>
    );
  }
  if (!isCollector) {
    return (
      <View className={parts.container}>
        <Text className={parts.title} accessibilityRole="header">Compartir ubicación</Text>
        <Notice kind="warning">Esta pantalla es solo para cuentas de cobrador. Para ver la ubicación de un servicio usá «Ubicación del servicio».</Notice>
      </View>
    );
  }

  const selected = services.status === 'ready' ? services.pages.services.find(item => item.id === selectedId) : undefined;
  const lastTime = last ? formatUruguayDateTime(last.response.recibidaUtc) : undefined;

  const list = (
    <ServiceChooser
      services={services.status === 'ready' ? services.pages.services : []}
      selectedId={selectedId}
      disabled={sharing}
      onSelect={openService}
      onEndReached={loadMore}
      header={(
        <View className={parts.header}>
          <Text className={parts.title} accessibilityRole="header">Compartir ubicación</Text>
          <Text className={parts.muted}>Se envía la posición de este teléfono como la del ómnibus del servicio elegido.</Text>

          <View className={parts.section}>
            <Text className={parts.subtitle} accessibilityRole="header">1. Elegí el servicio</Text>
            {services.status === 'loading' && (
              <View className={parts.row} accessibilityLiveRegion="polite">
                <ActivityIndicator accessibilityLabel="Cargando servicios" color="#141414" />
                <Text className={parts.text}>Cargando tus servicios…</Text>
              </View>
            )}
            {services.status === 'error' && (
              <>
                <Notice kind="error">{services.message}</Notice>
                <Action label="Reintentar" secondary onPress={reload} />
              </>
            )}
            {services.status === 'empty' && (
              <>
                <Notice kind="info">No tenés servicios asignados.</Notice>
                <Action label="Actualizar" secondary onPress={reload} />
              </>
            )}
            {services.status === 'ready' && <Text className={parts.muted}>Tocá un servicio para ver los pasos y compartir.</Text>}
          </View>
          {sharing && selected && (
            <View className={parts.section}>
              <Notice kind="info">{`Compartiendo la ubicación de ${selected.origen} → ${selected.destino}.`}</Notice>
              <Action label="Ver envío" secondary onPress={() => setDetailOpen(true)} />
            </View>
          )}
        </View>
      )}
      footer={(
        <View className={parts.footer}>
          <MoreServices more={more} onRetry={loadMore} />
        </View>
      )}
    />
  );

  const detailScreen = detailOpen && selectedId ? (
    <ServiceDetailScreen onBack={() => setDetailOpen(false)}>
      <View className={parts.section}>
        <Text className={parts.title} accessibilityRole="header">
          {selected ? `${selected.origen} → ${selected.destino}` : 'Servicio elegido'}
        </Text>
        {selected && (
          <Text className={parts.text}>
            Programado: sale {localHour(selected.salida)} · llega {localHour(selected.llegada)} (hora de Uruguay)
          </Text>
        )}
      </View>

      <View className={parts.section}>
        <Text className={parts.subtitle} accessibilityRole="header">2. Permiso de ubicación</Text>
        {permission.state === 'checking' && (
          <View className={parts.row} accessibilityLiveRegion="polite">
            <ActivityIndicator accessibilityLabel="Comprobando permiso" color="#141414" />
            <Text className={parts.text}>Comprobando el permiso de ubicación…</Text>
          </View>
        )}
        {permission.state === 'askable' && (
          <>
            {permission.denied && (
              <Notice kind="warning">Permiso denegado: sin la ubicación no se puede compartir la posición. Podés volver a intentarlo cuando quieras.</Notice>
            )}
            <Text className={parts.text}>
              Para compartir la posición necesitamos tu ubicación solo mientras la app está abierta. No se usa en segundo plano y podés detener el envío cuando quieras.
            </Text>
            <Action label="Permitir ubicación" onPress={() => { void permission.request(); }} />
          </>
        )}
        {permission.state === 'blocked' && (
          <>
            <Notice kind="warning">El permiso de ubicación está denegado y el sistema no volverá a preguntar. Habilitalo en Ajustes y volvé a la app.</Notice>
            <Action label="Abrir Ajustes" onPress={permission.openSettings} />
          </>
        )}
        {permission.state === 'granted' && <Text className={parts.text}>Permiso concedido (ubicación mientras se usa la app).</Text>}
      </View>

      <View className={parts.section}>
        <Text className={parts.subtitle} accessibilityRole="header">3. Envío</Text>
        {!sharing ? (
          <Action label="Compartir" disabled={!selected || permission.state !== 'granted'} onPress={() => { void start(); }} />
        ) : (
          <Action label="Detener" onPress={stop} />
        )}
        {!selected && permission.state === 'granted' && <Text className={parts.muted}>Elegí un servicio para poder compartir.</Text>}
        {sharing && (
          <View className={parts.row} accessibilityLiveRegion="polite">
            <ActivityIndicator accessibilityLabel="Compartiendo" color="#141414" />
            <Text className={parts.text}>
              {publishing ? 'Enviando posición…'
                : `Compartiendo para ${selected ? `${selected.origen} → ${selected.destino}` : 'el servicio'}. Se envía como máximo cada ${periodSeconds.current} s.`}
            </Text>
          </View>
        )}
        {notice && <Notice kind="info">{notice}</Notice>}
        {problem && (
          <>
            <Notice kind="error">{problem.message}</Notice>
            {sharing && !stopsSharing.includes(problem.failure) && (
              <Action label="Reintentar envío" secondary disabled={publishing} onPress={retry} />
            )}
          </>
        )}
        {last && (
          <View className={parts.section} accessibilityLiveRegion="polite">
            <Text className={parts.subtitle}>Última publicación aceptada</Text>
            <Text className={parts.text}>Hora de recepción: {lastTime ?? 'no disponible'} (hora de Uruguay)</Text>
            <Text className={parts.text}>
              Precisión de la lectura: {last.accuracy === null ? 'no informada' : `±${Math.round(last.accuracy)} m`}
            </Text>
            <Text className={parts.text}>{periodicityText(last)}</Text>
          </View>
        )}
        {!last && !problem && sharing && <Text className={parts.muted}>Esperando la primera lectura de ubicación…</Text>}
      </View>
    </ServiceDetailScreen>
  ) : null;

  return <ListWithDetail list={list} detail={detailScreen} />;
}
