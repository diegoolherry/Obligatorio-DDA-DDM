import { useEffect, useState } from 'react';
import NetInfo, { type NetInfoState } from '@react-native-community/netinfo';
import { Banner } from './Banner';

export function ConnectivityStatus() {
  const [offline, setOffline] = useState(false);

  useEffect(() => NetInfo.addEventListener((state: NetInfoState) => {
    setOffline(state.isConnected === false || state.isInternetReachable === false);
  }), []);

  if (!offline) return null;
  return (
    <Banner kind="offline" title="Sin conexión">
      Revisá la red y usá «Reintentar» en la pantalla cuando quieras volver a consultar la API.
    </Banner>
  );
}
