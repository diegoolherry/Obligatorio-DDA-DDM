import { useCallback, useEffect, useRef, useState } from 'react';
import { ActivityIndicator, ScrollView, Text, View } from 'react-native';
import type { AbonosViewState } from '../../contracts/abonos';
import type { IAuthenticationService } from '../../services/Authentication/IAuthenticationService';
import type { IAbonosService } from '../../services/Abonos/IAbonosService';
import { findAbono, isEmptyList, needsSetHeading, setHeading, sortedAbonos } from '../../services/Abonos/abonoFormat';
import { Banner } from '../ui/Banner';
import { AbonoCard } from './AbonoCard';
import { AbonoDetail } from './AbonoDetail';

export function MyAbonos({ session, service }: {
  session: Pick<IAuthenticationService, 'getState' | 'getRol'>;
  service: IAbonosService;
}) {
  const authenticated = session.getState().authenticated;
  const isPassenger = session.getRol() === 'pasajero';
  const allowed = authenticated && isPassenger;
  const [state, setState] = useState<AbonosViewState>({ status: 'loading' });
  const [openId, setOpenId] = useState<string | undefined>();
  const mounted = useRef(true);
  const counter = useRef(0);

  useEffect(() => {
    mounted.current = true;
    return () => { mounted.current = false; };
  }, []);

  const load = useCallback(() => {
    const id = ++counter.current;
    setState({ status: 'loading' });
    void service.listAbonos().then(result => {
      // A newer load wins over a late response.
      if (!mounted.current || id !== counter.current) return;
      setState(result.ok ? { status: 'ready', data: result.data } : { status: 'error', message: result.message });
    });
  }, [service]);

  useEffect(() => {
    if (!allowed) return undefined;
    load();
    return () => { counter.current++; };
  }, [allowed, load]);

  if (!allowed) {
    return (
      <View className="gap-3 p-4">
        <Text accessibilityRole="header" className="text-2xl font-bold text-ink-900">Mis abonos</Text>
        <Banner kind="warning">
          {!authenticated ? 'Ingresá como pasajero en la pestaña «Ingreso» para ver tus abonos.'
            : 'Esta pantalla es para cuentas de pasajero.'}
        </Banner>
      </View>
    );
  }

  const found = openId === undefined ? undefined : findAbono(state, openId);
  if (found) return <AbonoDetail found={found} onBack={() => setOpenId(undefined)} onOpen={setOpenId} />;

  const headings = needsSetHeading(state);
  return (
    <ScrollView contentContainerClassName="gap-4 p-4">
      <View>
        <Text accessibilityRole="header" className="text-3xl font-bold text-ink-900">Mis abonos</Text>
        <Text className="text-base text-ink-500">Un abono por tramo, con saldo y QR propios.</Text>
      </View>

      {state.status === 'loading' && (
        <View className="gap-4" accessibilityLiveRegion="polite">
          <View className="flex-row items-center gap-2">
            <ActivityIndicator accessibilityLabel="Cargando abonos" color="#141414" />
            <Text className="text-base text-ink-700">Cargando tus abonos…</Text>
          </View>
          {[0, 1].map(index => <View key={index} className="h-48 rounded-xl bg-surface-100" />)}
        </View>
      )}

      {state.status === 'error' && (
        <Banner kind="error" title="No pudimos cargar tus abonos" actionLabel="Reintentar" onAction={load}>
          {`${state.message} Tus abonos y sus saldos no cambiaron.`}
        </Banner>
      )}

      {isEmptyList(state) && (
        <View className="gap-4 py-6">
          <View className="items-center gap-2">
            <Text accessibilityRole="header" className="text-center text-xl font-bold text-ink-900">Todavía no tenés abonos asignados</Text>
            <Text className="text-center text-base text-ink-500">Cuando te asignen un abono, vas a ver acá uno por cada tramo de tu itinerario.</Text>
          </View>
          <Banner kind="info" title="¿Querés un abono?">
            Pedilo en la administración de Berrutti. Mientras tanto, podés comprar tickets sueltos en Buscar.
          </Banner>
        </View>
      )}

      {state.status === 'ready' && state.data.conjuntos.map(conjunto => (
        <View key={conjunto.asignacionId} className="gap-4">
          {headings && <Text accessibilityRole="header" className="text-lg font-bold text-ink-900">{setHeading(conjunto)}</Text>}
          {sortedAbonos(conjunto).map(abono => (
            <AbonoCard key={abono.id} abono={abono} total={conjunto.abonos.length} onOpen={setOpenId} />
          ))}
        </View>
      ))}
    </ScrollView>
  );
}
