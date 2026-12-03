import { ScrollView, Text, View } from 'react-native';
import type { AbonoNoticeTone, FoundAbono } from '../../services/Abonos/abonoFormat';
import {
  detailPresentation, paradasTitle, saldoText, tramoLabel, vigenciaLabel,
} from '../../services/Abonos/abonoFormat';
import { Button } from '../ui/Button';
import { QrCode } from '../Tickets/QrCode';
import { AbonoBadge, SaldoBar } from './AbonoCard';

// Complete literal class strings: NativeWind cannot see names built at runtime.
const noticeBox: Record<AbonoNoticeTone, string> = {
  info: 'rounded-lg bg-info-100 p-3',
  warning: 'rounded-lg bg-warning-100 p-3',
  neutral: 'rounded-lg bg-surface-100 p-3',
  error: 'rounded-lg bg-error-100 p-3',
};
const noticeText: Record<AbonoNoticeTone, string> = {
  info: 'text-base text-info-700',
  warning: 'text-base text-warning-800',
  neutral: 'text-base text-ink-700',
  error: 'text-base text-error-700',
};

export function AbonoDetail({ found, onBack, onOpen }: {
  found: FoundAbono;
  onBack: () => void;
  /** «Ver el otro tramo». */
  onOpen: (abonoId: string) => void;
}) {
  const { abono, total, other } = found;
  const { qr, notice, tone } = detailPresentation(abono);
  return (
    <ScrollView contentContainerClassName="gap-4 p-4">
      <View className="flex-row items-start justify-between gap-3">
        <View className="flex-1">
          <Text className="text-sm font-semibold text-ink-500">Abono · {tramoLabel(abono, total).toLowerCase()}</Text>
          <Text accessibilityRole="header" className="text-2xl font-bold text-ink-900">{abono.origen.nombre}</Text>
          <Text className="text-2xl font-bold text-ink-900">⇄ {abono.destino.nombre}</Text>
        </View>
        <AbonoBadge estado={abono.estado} />
      </View>
      <View className="gap-3 rounded-xl border border-border-200 bg-surface-0 p-4">
        {/* The QR exists only for an active abono; otherwise the reason replaces it (no code is drawn). */}
        {qr === 'active' && abono.qrOpaco !== null && (
          <View className="items-center">
            <QrCode value={abono.qrOpaco} dimmed={false} label={`Código QR del abono, ${paradasTitle(abono)}`} />
          </View>
        )}
        <View className={noticeBox[tone]} accessibilityLiveRegion="polite">
          <Text className={noticeText[tone]}>{notice}</Text>
        </View>
        <View className="flex-row gap-6">
          <View className="flex-1">
            <Text className="text-sm font-semibold text-ink-500">Vigencia</Text>
            <Text className="text-lg font-bold text-ink-900">{vigenciaLabel(abono.vigenteDesde)}</Text>
          </View>
          <View className="flex-1">
            <Text className="text-sm font-semibold text-ink-500">Saldo</Text>
            <Text className="text-lg font-bold text-ink-900">{saldoText(abono)} viajes</Text>
          </View>
        </View>
        <SaldoBar abono={abono} />
      </View>
      <Text className="text-base text-ink-500">El saldo se actualiza cuando el cobrador valida el abono.</Text>
      {other !== undefined && <Button label="Ver el otro tramo" variant="secondary" onPress={() => onOpen(other.id)} />}
      <Button label="Volver a mis abonos" variant="secondary" onPress={onBack} />
    </ScrollView>
  );
}
