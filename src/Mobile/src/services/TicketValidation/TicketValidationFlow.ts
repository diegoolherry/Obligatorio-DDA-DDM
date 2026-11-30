// Pure state machine of the collector's «Validar» flow. No React or Expo imports: the screen renders
// `state` and forwards events; this class owns the transitions and the single request per scan.
import type { ResultadoValidacionDto, TicketValidationFailure } from '../../contracts/ticketValidation';
import type { ITicketValidationService } from './ITicketValidationService';

/** Subset of the expo-camera permission response that decides the flow. */
export interface CameraPermissionInfo {
  status: 'granted' | 'undetermined' | 'denied';
  canAskAgain: boolean;
}

export type ValidationFlowState =
  | { kind: 'selecting'; servicioId: string | undefined }
  | { kind: 'permission-explain'; servicioId: string }
  | { kind: 'permission-denied'; servicioId: string }
  | { kind: 'scanning'; servicioId: string }
  | { kind: 'validating'; servicioId: string; code: string }
  | { kind: 'result'; servicioId: string; result: ResultadoValidacionDto }
  | { kind: 'network-error'; servicioId: string; code: string; failure: TicketValidationFailure; message: string };

type Listener = (state: ValidationFlowState) => void;

/**
 * UUID v4 for `idValidacion`. It is an idempotency key, not a secret: prefer the platform's crypto when present
 * (Hermes may not ship randomUUID) and fall back to Math.random.
 */
export function newIdValidacion(): string {
  const cryptoApi = (globalThis as { crypto?: { randomUUID?: () => string; getRandomValues?: (bytes: Uint8Array) => Uint8Array } }).crypto;
  if (typeof cryptoApi?.randomUUID === 'function') return cryptoApi.randomUUID();
  const bytes = new Uint8Array(16);
  if (typeof cryptoApi?.getRandomValues === 'function') cryptoApi.getRandomValues(bytes);
  else for (let i = 0; i < 16; i++) bytes[i] = Math.floor(Math.random() * 256);
  bytes[6] = (bytes[6]! & 0x0f) | 0x40;
  bytes[8] = (bytes[8]! & 0x3f) | 0x80;
  const hex = Array.from(bytes, byte => byte.toString(16).padStart(2, '0'));
  return `${hex.slice(0, 4).join('')}-${hex.slice(4, 6).join('')}-${hex.slice(6, 8).join('')}-${hex.slice(8, 10).join('')}-${hex.slice(10).join('')}`;
}

export class TicketValidationFlow {
  private current: ValidationFlowState = { kind: 'selecting', servicioId: undefined };
  private readonly listeners = new Set<Listener>();
  private readonly service: Pick<ITicketValidationService, 'validate'>;
  private readonly newId: () => string;
  /** Id of the scan on screen: created by the first read of a scan and kept for every «Reintentar» of that scan. */
  private scanId: string | undefined;
  private disposed = false;

  constructor(service: Pick<ITicketValidationService, 'validate'>, newId: () => string = newIdValidacion) {
    this.service = service;
    this.newId = newId;
  }

  get state(): ValidationFlowState {
    return this.current;
  }

  subscribe(listener: Listener): () => void {
    this.listeners.add(listener);
    listener(this.current);
    return () => { this.listeners.delete(listener); };
  }

  /** The tramo can only change while nothing is being validated or shown. */
  selectService(servicioId: string): void {
    if (this.current.kind !== 'selecting' || !servicioId) return;
    this.set({ kind: 'selecting', servicioId });
  }

  /** «Escanear» / «Volver a intentar»: the screen passes the camera permission it just read. */
  requestScan(permission: CameraPermissionInfo): void {
    const { current } = this;
    if (current.kind !== 'selecting' && current.kind !== 'permission-denied' && current.kind !== 'permission-explain') return;
    if (current.servicioId === undefined) return;
    this.set(this.afterPermission(current.servicioId, permission, true));
  }

  /** Answer of the system dialog (or of a re-read after Ajustes). */
  permissionAnswered(permission: CameraPermissionInfo): void {
    const { current } = this;
    if (current.kind !== 'permission-explain' && current.kind !== 'permission-denied') return;
    this.set(this.afterPermission(current.servicioId, permission, false));
  }

  /** «Cancelar» while scanning, or leaving the permission screens. */
  cancel(): void {
    const { current } = this;
    if (current.kind === 'scanning' || current.kind === 'permission-explain' || current.kind === 'permission-denied') {
      this.set({ kind: 'selecting', servicioId: current.servicioId });
    }
  }

  /**
   * A QR was read. Only the first read of a scan starts a request: while validating, after a result or
   * after an error the state is no longer `scanning`, so repeated barcode events fall through.
   */
  codeScanned(code: string): void {
    const { current } = this;
    if (current.kind !== 'scanning' || !code) return;
    this.scanId = this.newId(); // a new scan, a new id (even for the same code)
    this.validate(current.servicioId, code, this.scanId);
  }

  /** «Reintentar» after an error: resends the same code, service and idValidacion, so the API never applies the scan twice. */
  retry(): void {
    const { current } = this;
    if (current.kind !== 'network-error' || this.scanId === undefined) return;
    this.validate(current.servicioId, current.code, this.scanId);
  }

  /** «Escanear otro»: back to the camera for the same tramo (the permission was already granted). */
  scanAnother(): void {
    const { current } = this;
    if (current.kind !== 'result' && current.kind !== 'network-error') return;
    this.set({ kind: 'scanning', servicioId: current.servicioId });
  }

  /** «Cambiar tramo» after a result or an error: back to the picker, keeping the chosen service. */
  backToSelection(): void {
    const { current } = this;
    if (current.kind !== 'result' && current.kind !== 'network-error') return;
    this.set({ kind: 'selecting', servicioId: current.servicioId });
  }

  /** The session ended: forget everything, including any answer still in flight. */
  reset(): void {
    if (this.current.kind === 'selecting' && this.current.servicioId === undefined) return;
    this.set({ kind: 'selecting', servicioId: undefined });
  }

  /** Drops any late response and stops notifying (screen unmounted or session changed). */
  dispose(): void {
    this.disposed = true;
    this.listeners.clear();
  }

  private afterPermission(servicioId: string, permission: CameraPermissionInfo, mayExplain: boolean): ValidationFlowState {
    if (permission.status === 'granted') return { kind: 'scanning', servicioId };
    if (permission.status === 'undetermined' && mayExplain) return { kind: 'permission-explain', servicioId };
    return { kind: 'permission-denied', servicioId };
  }

  private validate(servicioId: string, code: string, idValidacion: string): void {
    const attempt: ValidationFlowState = { kind: 'validating', servicioId, code };
    this.set(attempt);
    void this.service.validate(code, servicioId, idValidacion).then(result => {
      // Ignore the answer unless it belongs to the attempt still on screen.
      if (this.disposed || this.current !== attempt) return;
      this.set(result.ok
        ? { kind: 'result', servicioId, result: result.data }
        : { kind: 'network-error', servicioId, code, failure: result.failure, message: result.message });
    }, () => {
      if (this.disposed || this.current !== attempt) return;
      this.set({ kind: 'network-error', servicioId, code, failure: 'network', message: 'No hubo respuesta del servidor. Todavía no sabemos si el ticket se validó.' });
    });
  }

  private set(next: ValidationFlowState): void {
    this.current = next;
    for (const listener of [...this.listeners]) listener(next);
  }
}
