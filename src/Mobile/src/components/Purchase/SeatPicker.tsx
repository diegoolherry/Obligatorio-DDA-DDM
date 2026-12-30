import { Pressable, Text, View } from 'react-native';
import type { AsientoDisponibilidadDto, AsientosServicioDto } from '../../contracts/purchase';
import { Banner } from '../ui/Banner';
import { Button } from '../ui/Button';

/** Seat plan of one leg as the purchase flow loaded it. noPlan: final, the service has no seat plan (API 409) or no longer exists (404); offline: no answer. */
export type SeatPlanLoad =
  | { state: 'loading' }
  | { state: 'ready'; plan: AsientosServicioDto }
  | { state: 'error'; message: string; noPlan: boolean; offline: boolean };

// Complete literal class strings per seat state: NativeWind cannot see names built at runtime.
const seatBox = {
  free: 'min-h-12 min-w-12 flex-1 items-center justify-center rounded-md border-2 border-primary-600 bg-surface-0 px-1 py-2 active:bg-primary-50',
  chosen: 'min-h-12 min-w-12 flex-1 items-center justify-center rounded-md border-2 border-primary-700 bg-primary-700 px-1 py-2',
  taken: 'min-h-12 min-w-12 flex-1 items-center justify-center rounded-md border-2 border-border-200 bg-surface-100 px-1 py-2',
};
const seatText = {
  free: 'text-base font-semibold text-primary-700',
  chosen: 'text-base font-semibold text-surface-0',
  taken: 'text-base text-ink-500',
};
// The word (and symbol) carries the state, so color is never the only signal.
// The symbol sits next to the number and the word goes below in a smaller size, so «Ocupado» fits a 4-column row on a phone.
const seatSymbol = { free: '', chosen: ' ✓', taken: ' ×' };
const seatWord = { free: 'Libre', chosen: 'Elegido', taken: 'Ocupado' };
const seatWordText = {
  free: 'text-sm text-primary-700',
  chosen: 'text-sm text-surface-0',
  taken: 'text-sm text-ink-500',
};

const rowsOf = (seats: AsientoDisponibilidadDto[], size: number): AsientoDisponibilidadDto[][] => {
  const rows: AsientoDisponibilidadDto[][] = [];
  for (let index = 0; index < seats.length; index += size) rows.push(seats.slice(index, index + size));
  return rows;
};

export function SeatPicker({ title, load, chosen, mustConfirm, confirmed, disabled, onChoose, onRetry }: {
  title: string; load: SeatPlanLoad; chosen: number | undefined;
  /** After a conflict every leg is confirmed again: a seat or the automatic assignment. */
  mustConfirm: boolean; confirmed: boolean; disabled: boolean;
  /** undefined = let the server assign the seat. */
  onChoose: (seat: number | undefined) => void; onRetry: () => void;
}) {
  const choice = chosen === undefined ? 'Asignación automática del servidor' : `Asiento ${chosen} elegido`;
  // FIN-048: with every seat taken there is nothing to choose or confirm; the purchase flow asks to accept standing.
  const full = load.state === 'ready' && load.plan.asientos.length > 0 && load.plan.asientos.every(seat => !seat.disponible);
  return (
    <View className="gap-2 rounded-md border border-border-200 p-3">
      <Text className="text-base font-semibold text-ink-900">{title}</Text>
      <Text className="text-sm text-ink-700">Elegir es opcional. La elección no reserva ni compra el asiento: se verifica recién al iniciar la compra.</Text>
      {load.state === 'loading' && <Text accessibilityLiveRegion="polite" className="text-base text-ink-900">Cargando asientos del tramo…</Text>}
      {load.state === 'error' && (
        <View className="gap-1">
          <Banner kind={load.offline ? 'offline' : 'error'}>{load.noPlan ? `${load.message} No se puede iniciar la compra de este itinerario.` : `${load.message} Reintentá para poder iniciar la compra.`}</Banner>
          {!load.noPlan && <Button label="Reintentar asientos del tramo" variant="secondary" disabled={disabled} onPress={onRetry} />}
        </View>
      )}
      {load.state === 'ready' && load.plan.asientos.length === 0 && (
        <Banner kind="info">No hay asientos para elegir en este tramo. Podés dejar que el servidor asigne el asiento.</Banner>
      )}
      {load.state === 'ready' && rowsOf(load.plan.asientos, 4).map(row => (
        <View key={row[0]!.numero} className="flex-row gap-2">
          {row.map(seat => {
            const kind = !seat.disponible ? 'taken' : seat.numero === chosen ? 'chosen' : 'free';
            return (
              <Pressable
                key={seat.numero} accessibilityRole="button"
                accessibilityLabel={`Asiento ${seat.numero}, ${seat.disponible ? 'disponible' : 'ocupado'}${kind === 'chosen' ? ', elegido' : ''}`}
                accessibilityState={{ selected: kind === 'chosen', disabled: disabled || !seat.disponible }}
                disabled={disabled || !seat.disponible} onPress={() => onChoose(seat.numero)} className={seatBox[kind]}
              >
                <Text className={seatText[kind]}>{seat.numero}{seatSymbol[kind]}</Text>
                <Text numberOfLines={1} className={seatWordText[kind]}>{seatWord[kind]}</Text>
              </Pressable>
            );
          })}
        </View>
      ))}
      <Text accessibilityLiveRegion="polite" className="text-sm text-ink-900">
        {full ? 'No quedan asientos en este tramo.' : mustConfirm && !confirmed ? 'Falta confirmar este tramo: elegí un asiento o la asignación automática.' : choice}
      </Text>
      {!full && (load.state !== 'error' || !load.noPlan) ? (
        <Button
          label={mustConfirm && !confirmed ? 'Confirmar asignación automática' : 'Dejar que el servidor asigne el asiento'}
          variant="secondary" disabled={disabled || (chosen === undefined && (!mustConfirm || confirmed))}
          onPress={() => onChoose(undefined)}
        />
      ) : null}
    </View>
  );
}
