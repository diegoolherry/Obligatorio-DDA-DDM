import type { ListaTicketsPasajeroDto, TicketPasajeroDto } from '../../contracts/tickets';

export interface TicketsCacheStorage {
  getItem(key: string): Promise<string | null>;
  setItem(key: string, value: string): Promise<void>;
  removeItem(key: string): Promise<void>;
}

export interface CachedTickets {
  data: ListaTicketsPasajeroDto;
  updatedAt: string;
}

const key = 'berrutti:passenger-tickets:v1';
const schemaVersion = 1;
const ticketFields = ['ticketId', 'estado', 'servicioId', 'tramoId', 'origenNombre', 'destinoNombre', 'salida', 'llegada',
  'politicaAsiento', 'numeroAsiento', 'qrOpaco', 'usadoUtc', 'parado'];
type Snapshot = CachedTickets & { schemaVersion: number; subject: string };

function record(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function validTicket(value: unknown): value is TicketPasajeroDto {
  return record(value)
    && Object.keys(value).every(field => ticketFields.includes(field))
    && typeof value.ticketId === 'string' && value.ticketId.length > 0
    && ['sinUsar', 'utilizado', 'vencido', 'anulado'].includes(String(value.estado))
    && typeof value.servicioId === 'string' && typeof value.tramoId === 'string'
    && typeof value.origenNombre === 'string' && typeof value.destinoNombre === 'string'
    && typeof value.salida === 'string' && typeof value.llegada === 'string'
    && ['sinAsiento', 'asignacionAutomatica'].includes(String(value.politicaAsiento))
    && (value.numeroAsiento === null || Number.isInteger(value.numeroAsiento))
    && typeof value.qrOpaco === 'string' && value.qrOpaco.length > 0
    && (value.usadoUtc === null || typeof value.usadoUtc === 'string')
    // FIN-048: absent in seated tickets and in caches written before this version.
    && (value.parado === undefined || typeof value.parado === 'boolean');
}

function toList(value: unknown): ListaTicketsPasajeroDto | undefined {
  if (!record(value) || !Array.isArray(value.vigentes) || !Array.isArray(value.anteriores)) return undefined;
  if (!value.vigentes.every(validTicket) || !value.anteriores.every(validTicket)) return undefined;
  return {
    vigentes: value.vigentes.map(ticket => ({ ...ticket })),
    anteriores: value.anteriores.map(ticket => ({ ...ticket })),
  };
}

export class TicketsCache {
  private readonly storage: TicketsCacheStorage;
  private readonly clock: () => string;
  private generation = 0;
  private pending: Promise<void> = Promise.resolve();

  constructor(storage: TicketsCacheStorage, clock: () => string = () => new Date().toISOString()) {
    this.storage = storage;
    this.clock = clock;
  }

  private enqueue<T>(operation: () => Promise<T>): Promise<T> {
    const next = this.pending.then(operation, operation);
    this.pending = next.then(() => undefined, () => undefined);
    return next;
  }

  async replace(subject: string, data: ListaTicketsPasajeroDto): Promise<boolean> {
    const safeData = toList(data);
    if (!subject || !safeData) return false;
    const generation = this.generation;
    try {
      await this.enqueue(async () => {
        if (generation !== this.generation) return;
        const snapshot: Snapshot = { schemaVersion, subject, updatedAt: this.clock(), data: safeData };
        await this.storage.setItem(key, JSON.stringify(snapshot));
      });
      return generation === this.generation;
    } catch { return false; }
  }

  async load(subject: string): Promise<CachedTickets | undefined> {
    const generation = this.generation;
    try {
      const raw = await this.enqueue(() => this.storage.getItem(key));
      if (generation !== this.generation || !raw) return undefined;
      const value: unknown = JSON.parse(raw);
      if (!record(value) || value.schemaVersion !== schemaVersion || value.subject !== subject
        || typeof value.updatedAt !== 'string' || !Number.isFinite(Date.parse(value.updatedAt))) return undefined;
      const data = toList(value.data);
      return data ? { data, updatedAt: value.updatedAt } : undefined;
    } catch { return undefined; }
  }

  async clear(currentSubject?: string): Promise<void> {
    this.generation++;
    await this.enqueue(async () => {
      if (currentSubject) {
        const raw = await this.storage.getItem(key);
        if (raw) {
          try {
            const value: unknown = JSON.parse(raw);
            if (record(value) && value.schemaVersion === schemaVersion && value.subject === currentSubject) return;
          } catch { /* Invalid data is removed below. */ }
        }
      }
      await this.storage.removeItem(key);
    }).catch(() => undefined);
  }
}
