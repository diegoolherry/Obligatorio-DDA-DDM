import type { ReactElement, ReactNode } from 'react';
import { ActivityIndicator, FlatList, Pressable, ScrollView, Text, View } from 'react-native';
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

/** radio: a choice inside the same screen; button: opens the service detail. */
type OptionRole = 'radio' | 'button';

function ServiceOption({ item, selected, disabled, role, onSelect }: {
  item: ServicioUbicacionDto; selected: boolean; disabled: boolean; role: OptionRole; onSelect: (id: string) => void;
}) {
  const label = `${item.origen} a ${item.destino}, sale ${localHour(item.salida)}, llega ${localHour(item.llegada)}`;
  return (
    <Pressable accessibilityRole={role} accessibilityLabel={label}
      accessibilityHint={role === 'button' ? 'Abre el detalle del servicio' : undefined}
      accessibilityState={{ selected, disabled }} disabled={disabled} onPress={() => onSelect(item.id)}
      className={selected
        ? 'min-h-12 gap-1 rounded-md border-2 border-ink-900 bg-ink-900 p-3 active:opacity-80'
        : 'min-h-12 gap-1 rounded-md border-2 border-ink-300 bg-surface-0 p-3 active:bg-surface-100'}>
      <Text className={selected ? 'text-base font-semibold text-surface-0' : 'text-base font-semibold text-ink-900'}>
        {role === 'radio' ? (selected ? '● ' : '○ ') : ''}{item.origen} → {item.destino}{role === 'button' ? '  ›' : ''}
      </Text>
      <Text className={selected ? 'text-base text-surface-0' : 'text-base text-ink-500'}>
        Sale {localHour(item.salida)} · llega {localHour(item.llegada)} (hora de Uruguay)
      </Text>
    </Pressable>
  );
}

/**
 * The list screen: today's services in a FlatList, with the rest of the list screen as header and
 * footer so the list is never nested in a ScrollView. onEndReached asks for the next page.
 * Tapping a service opens its detail; when disabled, only the marked service can be opened.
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
        <ServiceOption item={item} selected={item.id === selectedId} disabled={disabled && item.id !== selectedId}
          role="button" onSelect={onSelect} />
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
        <ServiceOption key={item.id} item={item} selected={item.id === selectedId} disabled={false} role="radio" onSelect={onSelect} />
      ))}
    </View>
  );
}

/**
 * List → detail inside one tab. The list is never hidden with display none nor resized (a collapsed
 * list can lose its scroll offset on Android): it keeps its layout and the detail is drawn on top in an
 * opaque absolute overlay. While the detail is open the list is removed from touches and accessibility,
 * so «Volver a la lista» returns to the same scroll position with the loaded pages kept.
 */
export function ListWithDetail({ list, detail }: { list: ReactElement; detail: ReactElement | null }) {
  return (
    <View className="flex-1">
      <View className="flex-1"
        accessibilityElementsHidden={detail ? true : false}
        importantForAccessibility={detail ? 'no-hide-descendants' : 'auto'}
        pointerEvents={detail ? 'none' : 'auto'}>
        {list}
      </View>
      {detail && <View className="absolute inset-0 bg-surface-50">{detail}</View>}
    </View>
  );
}

/** The detail screen of a service: «Volver a la lista» first, then the content without the list above it. */
export function ServiceDetailScreen({ onBack, children }: { onBack: () => void; children: ReactNode }) {
  return (
    <ScrollView className="flex-1" contentContainerClassName={parts.container}>
      <Action label="Volver a la lista" secondary onPress={onBack} />
      {children}
    </ScrollView>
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
