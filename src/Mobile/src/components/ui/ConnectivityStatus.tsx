import { useEffect, useState } from 'react';
import { Pressable, Text, View } from 'react-native';
import NetInfo, { type NetInfoState } from '@react-native-community/netinfo';
import { nextNotice, type ConnectivityNotice } from './connectivityNotice';

// Compact, right-aligned notice instead of a full-width banner (FIN-035). The words carry the state, never color alone.
export function ConnectivityStatus() {
  const [notice, setNotice] = useState<ConnectivityNotice>('hidden');

  useEffect(() => NetInfo.addEventListener((state: NetInfoState) => {
    const offline = state.isConnected === false || state.isInternetReachable === false;
    setNotice(current => nextNotice(current, offline ? 'offline' : 'online'));
  }), []);

  if (notice === 'hidden') return null;
  if (notice === 'indicator') {
    return (
      <View accessibilityLiveRegion="polite" className="mx-4 mt-2 self-end rounded-full bg-ink-900 px-3 py-1">
        <Text className="text-sm font-semibold text-surface-0">Sin conexión</Text>
      </View>
    );
  }
  return (
    <View accessibilityLiveRegion="polite" className="mx-4 mt-2 max-w-xs flex-row items-start gap-1 self-end rounded-lg bg-ink-900 py-1 pl-3">
      <View className="flex-1 py-2">
        <Text className="text-base font-bold text-surface-0">Sin conexión</Text>
        <Text className="text-sm text-surface-0">Revisá la red y usá «Reintentar» en la pantalla.</Text>
      </View>
      <Pressable
        accessibilityRole="button" accessibilityLabel="Cerrar aviso de sin conexión"
        onPress={() => setNotice(current => nextNotice(current, 'dismiss'))}
        className="min-h-12 min-w-12 items-center justify-center rounded-md active:bg-ink-700"
      >
        <Text className="text-xl font-bold text-surface-0">×</Text>
      </Pressable>
    </View>
  );
}
