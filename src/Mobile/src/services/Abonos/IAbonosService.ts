import type { AbonosResult, ListaAbonosPasajeroDto } from '../../contracts/abonos';

export interface IAbonosService {
  /** Pasajero: the signed-in passenger's abono sets in force, with saldo, state and (only when active) the QR. */
  listAbonos(): Promise<AbonosResult<ListaAbonosPasajeroDto>>;
}
