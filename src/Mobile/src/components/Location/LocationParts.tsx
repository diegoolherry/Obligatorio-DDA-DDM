import type { ReactElement } from 'react';
import { ActivityIndicator, FlatList, Pressable, Text, View } from 'react-native';
import type { ServicioUbicacionDto } from '../../contracts/location';
import type { MoreState } from '../../hooks/useServicePages';
import { localHour } from '../../services/Location/locationFormat';
import { Banner } from '../ui/Banner';
import { Button } from '../ui/Button';

export function Action({ label, disabled = false, secondary = false, onPress }: {
  label: string; disabled?: boolean; secondary?: boolean; onPress: () => void;
}) {
  return <Button label={label} variant={secondary ? 'secondary' : 'primary'} disabled={disabled} onPress={onPress} />;
}

/** Message box; the banner prefix keeps the meaning without relying on color. */
export function Notice({ kind, children }: { kind: 'error' | 'warning' | 'info'; children: string }) {
  return <Banner kind={kind}>{children}</Banner>;
}

function ServiceOption({ item, selected, disabled, onSelect }: {
  item: ServicioUbicacionDto; selected: boolean; disabled: boolean; onSelect: (id: string) => void;
}) {
  const label = `${item.origen} a ${item.destino}, sale ${localHour(item.salida)}, llega ${localHour(item.llegada)}`;
  return (
    <Pressable accessibilityRole="radio" accessibilityLabel={label}
      accessibilityState={{ selected, disabled }} disabled={disabled} onPress={() => onSelect(item.id)}
      className={selected
        ? 'min-h-12 gap-1 rounded-md border-2 border-ink-900 bg-ink-900 p-3 active:opacity-80'
        : 'min-h-12 gap-1 rounded-md border-2 border-ink-300 bg-surface-0 p-3 active:bg-surface-100'}>
      <Text className={selected ? 'text-base font-semibold text-surface-0' : 'text-base font-semibold text-ink-900'}>
        {selected ? '● ' : '○ '}{item.origen} → {item.destino}
      </Text>
      <Text className={selected ? 'text-base text-surface-0' : 'text-base text-ink-500'}>
        Sale {localHour(item.salida)} · llega {localHour(item.llegada)} (hora de Uruguay)
      </Text>
    </Pressable>
  );
}

/**
 * The screen's scroll container: today's services in a FlatList, with the rest of the screen
 * as header and footer so the list is never nested in a ScrollView. onEndReached asks for the next page.
 */
export function ServiceChooser({ services, selectedId, disabled = false, onSelect, onEndReached, header, footer }: {
  services: ServicioUbicacionDto[]; selectedId: string | undefined; disabled?: boolean; onSelect: (id: string) => void;
  onEndReached: () => void; header: ReactElement; footer: ReactElement;
}) {
  return (
    <FlatList
      data={services}
      keyExtractor={item => item.id}
      renderItem={({ item }) => (
        <ServiceOption item={item} selected={item.id === selectedId} disabled={disabled} onSelect={onSelect} />
      )}
      extraData={`${selectedId ?? ''}|${disabled ? 1 : 0}`}
      ListHeaderComponent={header}
      ListFooterComponent={footer}
      onEndReached={onEndReached}
      onEndReachedThreshold={0.5}
      contentContainerClassName={parts.list}
    />
  );
}

/** The same options in a plain group, for screens that already scroll (the ticket validation chooser). */
export function ServiceOptions({ services, selectedId, onSelect }: {
  services: ServicioUbicacionDto[]; selectedId: string | undefined; onSelect: (id: string) => void;
}) {
  return (
    <View className={parts.section} accessibilityRole="radiogroup">
      {services.map(item => (
        <ServiceOption key={item.id} item={item} selected={item.id === selectedId} disabled={false} onSelect={onSelect} />
      ))}
    </View>
  );
}

/** End of the list: loading or failure of the next page, with retry. */
export function MoreServices({ more, onRetry }: { more: MoreState; onRetry: () => void }) {
  if (more.status === 'loading') {
    return (
      <View className={parts.row} accessibilityLiveRegion="polite">
        <ActivityIndicator accessibilityLabel="Cargando más servicios" color="#141414" />
        <Text className={parts.text}>Cargando más servicios…</Text>
      </View>
    );
  }
  if (more.status === 'error') {
    return (
      <>
        <Notice kind="error">{more.message}</Notice>
        <Action label="Reintentar" secondary onPress={onRetry} />
      </>
    );
  }
  return null;
}

/** Complete class strings shared by the location screens (NativeWind needs them literal). */
export const parts = {
  title: 'text-2xl font-bold text-ink-900',
  subtitle: 'text-lg font-bold text-ink-900',
  text: 'text-base text-ink-900',
  muted: 'text-base text-ink-500',
  section: 'gap-2',
  row: 'min-h-12 flex-row items-center gap-2',
  container: 'flex-grow gap-4 p-6',
  /** FlatList content: services 8 px apart; header and footer add their own spacing. */
  list: 'flex-grow gap-2 p-6',
  header: 'gap-4 pb-2',
  footer: 'gap-4 pt-2',
} as const;
