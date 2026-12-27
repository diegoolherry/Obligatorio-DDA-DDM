import { ScrollView, Text, View } from 'react-native';
import type { TicketPasajeroDto } from '../../contracts/tickets';
import {
  detailPresentation, formatDate, formatTime, routeTitle, seatLabel,
} from '../../services/Tickets/ticketFormat';
import { Button } from '../ui/Button';
import { Banner } from '../ui/Banner';
import { QrCode } from './QrCode';
import { TicketBadge } from './TicketCard';

export function TicketDetail({ ticket, cachedAt, onBack }: { ticket: TicketPasajeroDto; cachedAt?: string; onBack: () => void }) {
  const { qr, notice } = detailPresentation(ticket);
  const seat = seatLabel(ticket);
  return (
    <ScrollView contentContainerClassName="gap-4 p-4">
      {cachedAt !== undefined && (
        <Banner kind="warning" title={qr === 'hidden' ? 'Copia sin conexión' : 'QR de copia sin conexión'}>
          {`Última actualización: ${new Date(cachedAt).toLocaleString('es-UY')}. Puede no estar al día; el cobrador valida con la API.`}
        </Banner>
      )}
      <View className="flex-row items-start justify-between gap-3">
        <Text accessibilityRole="header" className="flex-1 text-2xl font-bold text-ink-900">{routeTitle(ticket)}</Text>
        <TicketBadge estado={ticket.estado} />
      </View>
      <View className="gap-3 rounded-xl border border-border-200 bg-surface-0 p-4">
        {qr !== 'hidden' && (
          <View className="items-center">
            <QrCode value={ticket.qrOpaco} dimmed={qr === 'dimmed'} />
          </View>
        )}
        {qr === 'active'
          ? <Text className="text-center text-base text-ink-700">{notice}</Text>
          : (
            <View className="rounded-lg bg-surface-100 p-3" accessibilityLiveRegion="polite">
              <Text className="text-base text-ink-700">{notice}</Text>
            </View>
          )}
        <View className="flex-row gap-6">
          <View className="flex-1">
            <Text className="text-sm font-semibold text-ink-500">Servicio</Text>
            <Text className="text-lg font-bold text-ink-900">
              {formatTime(ticket.salida)} · {ticket.origenNombre} – {ticket.destinoNombre}
            </Text>
          </View>
          <View className="flex-1">
            <Text className="text-sm font-semibold text-ink-500">Fecha</Text>
            <Text className="text-lg font-bold text-ink-900">{formatDate(ticket.salida)}</Text>
          </View>
        </View>
        {seat !== undefined && (
          <View>
            <Text className="text-sm font-semibold text-ink-500">Asiento</Text>
            <Text className="text-lg font-bold text-ink-900">{seat}</Text>
          </View>
        )}
      </View>
      <Button label="Volver a mis tickets" variant="secondary" onPress={onBack} />
    </ScrollView>
  );
}
