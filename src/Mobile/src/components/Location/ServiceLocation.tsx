import { useCallback, useEffect, useRef, useState } from 'react';
import { ActivityIndicator, Text, View } from 'react-native';
import type { ConsultaUbicacionResponse } from '../../contracts/location';
import type { IAuthenticationService } from '../../services/Authentication/IAuthenticationService';
import type { ILocationService } from '../../services/Location/ILocationService';
import { formatAge, formatUruguayDateTime, localHour, serviceMapView } from '../../services/Location/locationFormat';
import { useServicePages } from '../../hooks/useServicePages';
import { Action, ListWithDetail, MoreServices, Notice, ServiceChooser, ServiceDetailScreen, parts } from './LocationParts';
import { ServiceMap } from './ServiceMap';

type DetailState =
  | { status: 'idle' }
  | { status: 'loading' }
  | { status: 'error'; message: string }
  | { status: 'ready'; data: ConsultaUbicacionResponse };

export function ServiceLocation({ session, service }: {
  session: Pick<IAuthenticationService, 'getState' | 'getRol'>;
  service: ILocationService;
}) {
  const authenticated = session.getState().authenticated;
  const isPassenger = session.getRol() === 'pasajero';
  const allowed = authenticated && isPassenger;
  const [selectedId, setSelectedId] = useState<string | undefined>();
  const [detailOpen, setDetailOpen] = useState(false);
  const [detail, setDetail] = useState<DetailState>({ status: 'idle' });
  const mounted = useRef(true);
  const detailCounter = useRef(0);

  useEffect(() => {
    mounted.current = true;
    return () => { mounted.current = false; };
  }, []);

  const listPage = useCallback((page: number, size: number) => service.listPassengerServices(page, size), [service]);
  const { services, more, reload, loadMore } = useServicePages(listPage, allowed);

  const loadDetail = useCallback((serviceId: string) => {
    const id = ++detailCounter.current;
    setDetail({ status: 'loading' });
    void service.getServiceLocation(serviceId).then(result => {
      // A newer selection or refresh wins over a late response.
      if (!mounted.current || id !== detailCounter.current) return;
      setDetail(result.ok ? { status: 'ready', data: result.data } : { status: 'error', message: result.message });
    });
  }, [service]);

  useEffect(() => {
    if (!allowed) return undefined;
    return () => { detailCounter.current++; };
  }, [allowed]);

  function select(serviceId: string) {
    setSelectedId(serviceId);
    loadDetail(serviceId);
    setDetailOpen(true);
  }

  if (!authenticated || !isPassenger) {
    return (
      <View className={parts.container}>
        <Text className={parts.title} accessibilityRole="header">Ubicación del servicio</Text>
        <Notice kind="warning">
          {!authenticated ? 'Ingresá como pasajero en la pestaña «Ingreso» para ver la ubicación de un servicio.'
            : 'Esta pantalla es para cuentas de pasajero. Para compartir la ubicación usá «Compartir ubicación».'}
        </Notice>
      </View>
    );
  }

  const list = (
    <ServiceChooser
      services={services.status === 'ready' ? services.pages.services : []}
      selectedId={selectedId}
      onSelect={select}
      onEndReached={loadMore}
      header={(
        <View className={parts.header}>
          <Text className={parts.title} accessibilityRole="header">Ubicación del servicio</Text>
          <Text className={parts.muted}>Ubicación aproximada: puede no coincidir con la posición exacta del ómnibus.</Text>

          <View className={parts.section}>
            <Text className={parts.subtitle} accessibilityRole="header">Servicios</Text>
            {services.status === 'loading' && (
              <View className={parts.row} accessibilityLiveRegion="polite">
                <ActivityIndicator accessibilityLabel="Cargando servicios" color="#141414" />
                <Text className={parts.text}>Cargando servicios…</Text>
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
                <Notice kind="info">No hay servicios para mostrar.</Notice>
                <Action label="Actualizar lista" secondary onPress={reload} />
              </>
            )}
            {services.status === 'ready' && <Text className={parts.muted}>Tocá un servicio para ver dónde está.</Text>}
          </View>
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
        {detail.status === 'loading' && (
          <View className={parts.row} accessibilityLiveRegion="polite">
            <ActivityIndicator accessibilityLabel="Consultando ubicación" color="#141414" />
            <Text className={parts.text}>Consultando ubicación…</Text>
          </View>
        )}
        {detail.status === 'error' && (
          <>
            <Notice kind="error">{detail.message}</Notice>
            <Action label="Reintentar" secondary onPress={() => loadDetail(selectedId)} />
          </>
        )}
        {detail.status === 'ready' && <Detail data={detail.data} />}
        {detail.status !== 'loading' && detail.status !== 'idle' && (
          <Action label="Actualizar ubicación" secondary onPress={() => loadDetail(selectedId)} />
        )}
      </View>
    </ServiceDetailScreen>
  ) : null;

  return <ListWithDetail list={list} detail={detailScreen} />;
}

function Detail({ data }: { data: ConsultaUbicacionResponse }) {
  const position = data.ultimaPosicion;
  const updated = position ? formatUruguayDateTime(position.recibidaUtc) : undefined;
  const hasArrival = data.llegadaAproximada !== null && data.estadoDemora !== 'sinDatos';
  const mapView = serviceMapView(data);
  return (
    <View className={parts.section}>
      <Text className={parts.subtitle} accessibilityRole="header">{data.servicio.origen} → {data.servicio.destino}</Text>
      <Text className={parts.text}>
        Programado: sale {localHour(data.servicio.salida)} · llega {localHour(data.servicio.llegada)} (hora de Uruguay)
      </Text>

      <Text className={parts.subtitle} accessibilityRole="header">Última posición</Text>
      {position === null ? (
        <Notice kind="info">Todavía no se recibieron posiciones de este servicio.</Notice>
      ) : (
        <>
          {mapView && <ServiceMap view={mapView} title={`${data.servicio.origen} → ${data.servicio.destino}`} />}
          <Text className={parts.text}>Latitud {position.latitud.toFixed(6)} · longitud {position.longitud.toFixed(6)}</Text>
          <Text className={parts.text}>Actualizada: {updated ?? 'fecha no disponible'} (hora de Uruguay)</Text>
          <Text className={parts.text}>Antigüedad: {formatAge(position.antiguedadSegundos)}</Text>
          {data.desactualizada && (
            <Notice kind="warning">
              {`Desactualizada: la última posición supera el umbral de ${data.parametros.umbralDesactualizacionSegundos} s. No la tomes como la ubicación actual.`}
            </Notice>
          )}
        </>
      )}

      <Text className={parts.subtitle} accessibilityRole="header">Llegada y demora</Text>
      {hasArrival && data.llegadaAproximada !== null ? (
        <>
          <Text className={parts.text}>Llegada aproximada: {localHour(data.llegadaAproximada)} (hora de Uruguay)</Text>
          <Text className={parts.text}>
            Estado: {data.estadoDemora === 'conDemora' ? 'con demora' : 'en horario'} (tolerancia {data.parametros.toleranciaDemoraMinutos} min)
          </Text>
        </>
      ) : (
        <Notice kind="info">{`Llegada y demora no disponibles. Motivo: ${data.motivo ?? 'sin datos suficientes.'}`}</Notice>
      )}

      <Text className={parts.subtitle} accessibilityRole="header">Parámetros del servicio</Text>
      <Text className={parts.text}>Periodicidad de publicación: {data.parametros.periodicidadSegundos} s</Text>
      <Text className={parts.text}>Umbral de desactualización: {data.parametros.umbralDesactualizacionSegundos} s</Text>
      <Text className={parts.text}>Velocidad promedio: {data.parametros.velocidadPromedioKmH} km/h</Text>
      <Text className={parts.text}>Tolerancia de demora: {data.parametros.toleranciaDemoraMinutos} min</Text>
      <Text className={parts.muted}>
        Datos aproximados.
      </Text>
    </View>
  );
}
