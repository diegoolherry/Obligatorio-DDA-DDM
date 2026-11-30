import { Pressable, Text, View } from 'react-native';
import type { AbonoPasajeroDto } from '../../contracts/abonos';
import {
  cardAccessibilityLabel, cardAction, estadoBadge, saldoFraction, saldoText, tramoLabel, vigenciaLabel,
} from '../../services/Abonos/abonoFormat';
import type { AbonoBadgeKind } from '../../services/Abonos/abonoFormat';

// Complete literal class strings: NativeWind cannot see names built at runtime.
const badgeBox: Record<AbonoBadgeKind, string> = {
  success: 'flex-row items-center gap-1 self-start rounded-full bg-success-100 px-3 py-1',
  neutral: 'flex-row items-center gap-1 self-start rounded-full bg-surface-100 px-3 py-1',
  warning: 'flex-row items-center gap-1 self-start rounded-full bg-warning-100 px-3 py-1',
  error: 'flex-row items-center gap-1 self-start rounded-full bg-error-100 px-3 py-1',
};
const badgeText: Record<AbonoBadgeKind, string> = {
  success: 'text-sm font-semibold text-success-700',
  neutral: 'text-sm font-semibold text-ink-700',
  warning: 'text-sm font-semibold text-warning-800',
  error: 'text-sm font-semibold text-error-700',
};
const barFill: Record<AbonoBadgeKind, string> = {
  success: 'h-full rounded-full bg-success-700',
  neutral: 'h-full rounded-full bg-ink-500',
  warning: 'h-full rounded-full bg-warning-800',
  error: 'h-full rounded-full bg-error-700',
};

/** Icon plus word: the state is never conveyed by color alone. */
export function AbonoBadge({ estado }: { estado: AbonoPasajeroDto['estado'] }) {
  const badge = estadoBadge(estado);
  return (
    <View className={badgeBox[badge.kind]}>
      <Text accessibilityElementsHidden importantForAccessibility="no" className={badgeText[badge.kind]}>{badge.icon}</Text>
      <Text className={badgeText[badge.kind]}>{badge.label}</Text>
    </View>
  );
}

/** Saldo bar: the width is a percentage, the numbers beside it carry the meaning. */
export function SaldoBar({ abono }: { abono: AbonoPasajeroDto }) {
  const width = `${Math.round(saldoFraction(abono) * 100)}%` as const;
  return (
    <View className="h-3 overflow-hidden rounded-full bg-surface-100" accessibilityElementsHidden importantForAccessibility="no">
      <View className={barFill[estadoBadge(abono.estado).kind]} style={{ width }} />
    </View>
  );
}

export function AbonoCard({ abono, total, onOpen }: { abono: AbonoPasajeroDto; total: number; onOpen: (abonoId: string) => void }) {
  return (
    <Pressable
      accessibilityRole="button" accessibilityLabel={cardAccessibilityLabel(abono, total)}
      onPress={() => onOpen(abono.id)}
      className="gap-3 rounded-xl border border-border-200 bg-surface-0 p-4 active:bg-surface-100"
    >
      <View className="flex-row items-start justify-between gap-3">
        <View className="flex-1">
          <Text className="text-sm font-semibold text-ink-500">{tramoLabel(abono, total)}</Text>
          <Text className="text-xl font-bold text-ink-900">{abono.origen.nombre}</Text>
          <Text className="text-xl font-bold text-ink-900">⇄ {abono.destino.nombre}</Text>
        </View>
        <AbonoBadge estado={abono.estado} />
      </View>
      <View className="h-px bg-border-200" />
      <View className="flex-row items-end justify-between gap-3">
        <View>
          <Text className="text-sm font-semibold text-ink-500">Vigencia</Text>
          <Text className="text-lg font-bold text-ink-900">{vigenciaLabel(abono.vigenteDesde)}</Text>
        </View>
        <View className="items-end">
          <Text className="text-sm font-semibold text-ink-500">Saldo</Text>
          <Text className="text-2xl font-extrabold text-ink-900">{saldoText(abono)}</Text>
        </View>
      </View>
      <SaldoBar abono={abono} />
      <View className="min-h-12 flex-row items-center justify-between">
        <Text className="text-lg font-bold text-primary-700">{cardAction(abono)}</Text>
        <Text className="text-2xl text-primary-700">›</Text>
      </View>
    </Pressable>
  );
}
