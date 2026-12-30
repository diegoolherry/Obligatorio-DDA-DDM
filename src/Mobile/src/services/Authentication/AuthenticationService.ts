import type { IAuthenticationService } from './IAuthenticationService';
import type { SolicitudIngresoDto, SolicitudRecuperacionDto, SolicitudRegistroDto } from '../../contracts/authentication';
import type { RolIngreso } from '../../contracts/authentication';
import type {
  AuthenticationResult, AuthorizedRequest, AuthorizedResult, SessionState,
} from '../../contracts/session';
import type { TramoParadoDto } from '../../contracts/purchase';

type Operation = 'ingreso' | 'salida' | 'prueba-pasajero' | 'prueba-cobrador';
const requiredEmail = 'El correo es obligatorio.';
const requiredPassword = 'La contraseña es obligatoria.';
const knownValidation = [requiredEmail, 'El correo no es válido.', requiredPassword];
const registrationMessages = {
  nameRequired: 'El nombre es obligatorio.',
  nameLength: 'El nombre admite hasta 100 caracteres.',
  emailLength: 'El correo admite hasta 254 caracteres.',
  passwordLength: 'La contraseña debe tener entre 8 y 255 caracteres.',
};
const knownRegistrationValidation = [
  ...Object.values(registrationMessages), requiredEmail, 'El correo no es válido.', requiredPassword,
];
const duplicateEmailCode = 'correoRegistrado';
const recoveryUnavailableCode = 'recuperacionNoDisponible';
const registrationSuccess = 'Cuenta creada. Ingresá con tu correo y contraseña.';
const networkMessage = 'No se pudo conectar con la API o se agotó el tiempo. Revisá la conexión y reintentá.';
const configurationMessage = 'Configurá EXPO_PUBLIC_API_URL con la raíz HTTPS de la API, sin credenciales, query ni fragmento.';

/** .NET EmailAddressAttribute: no line breaks and exactly one '@' that is neither first nor last. */
function emailLikeDotnet(value: string): boolean {
  const at = value.indexOf('@');
  return !/[\r\n]/.test(value) && at > 0 && at === value.lastIndexOf('@') && at !== value.length - 1;
}

/** Same rules and messages as SolicitudRegistroDto in the API; the server stays authoritative. */
export function validateRegistration(request: SolicitudRegistroDto): string[] {
  const messages: string[] = [];
  if (!request.nombre.trim()) messages.push(registrationMessages.nameRequired);
  else if (request.nombre.length > 100) messages.push(registrationMessages.nameLength);
  if (!request.correo.trim()) messages.push(requiredEmail);
  else if (request.correo.length > 254) messages.push(registrationMessages.emailLength);
  else if (!emailLikeDotnet(request.correo)) messages.push('El correo no es válido.');
  if (!request.contrasena.trim()) messages.push(requiredPassword);
  else if (request.contrasena.length < 8 || request.contrasena.length > 255) messages.push(registrationMessages.passwordLength);
  return messages;
}
/** Same rules and messages as SolicitudRecuperacionDto in the API. */
export function validateRecovery(request: SolicitudRecuperacionDto): string[] {
  if (!request.correo.trim()) return [requiredEmail];
  return emailLikeDotnet(request.correo) ? [] : ['El correo no es válido.'];
}
const unauthenticated: AuthenticationResult = {
  outcome: 'unauthenticated', message: 'La sesión no es válida o venció. Ingresá nuevamente.',
};
const cancelled: AuthenticationResult = { outcome: 'cancelled', message: 'Solicitud descartada; sin confirmación remota.' };
const invalid: AuthenticationResult = { outcome: 'invalidResponse', message: 'Respuesta inválida del servidor. Reintentá.' };

function record(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}
function validIdentity(value: unknown): value is Record<string, unknown> {
  return record(value) && typeof value.identificadorUsuario === 'string'
    && /^[A-Za-z0-9_-]{43}$/.test(value.identificadorUsuario)
    && typeof value.rol === 'string'
    && ['pasajero', 'cobrador', 'administrador'].includes(value.rol);
}
/** '' without query, '?a=1&b=2' for letter keys and non-negative integers, undefined if anything else. */
function queryString(query: Record<string, number> | undefined): string | undefined {
  if (query === undefined) return '';
  if (query === null || typeof query !== 'object' || Array.isArray(query)) return undefined;
  const pairs: string[] = [];
  for (const [key, value] of Object.entries(query)) {
    if (!/^[A-Za-z]+$/.test(key) || typeof value !== 'number' || !Number.isSafeInteger(value) || value < 0) return undefined;
    pairs.push(`${key}=${value}`);
  }
  return pairs.length === 0 ? '' : `?${pairs.join('&')}`;
}

const maxReasonLength = 300;
const maxStandingBodyLength = 8192;
const maxStandingLegs = 10;
const maxStopNameLength = 200;
const boundedName = (value: unknown): value is string =>
  typeof value === 'string' && value.length > 0 && value.length <= maxStopNameLength;
/**
 * FIN-048: the legs of a 409 requiereViajarParado, the only object body of an error that is read.
 * The legs are rebuilt field by field, so neither the server message nor any other property leaves the session.
 */
function standingLegsOf(text: string): TramoParadoDto[] | undefined {
  if (text.length > maxStandingBodyLength) return undefined;
  let value: unknown;
  try { value = JSON.parse(text); } catch { return undefined; }
  if (!record(value) || value.codigo !== 'requiereViajarParado' || !Array.isArray(value.tramos)
    || value.tramos.length < 1 || value.tramos.length > maxStandingLegs) return undefined;
  const legs: TramoParadoDto[] = [];
  for (const item of value.tramos as unknown[]) {
    if (!record(item)) return undefined;
    const { orden, servicioId, origenNombre, destinoNombre } = item;
    if (typeof orden !== 'number' || !Number.isInteger(orden) || orden < 1 || legs.some(leg => leg.orden === orden)
      || typeof servicioId !== 'string' || !/^[A-Za-z0-9-]{1,50}$/.test(servicioId)
      || !boundedName(origenNombre) || !boundedName(destinoNombre)) return undefined;
    legs.push({ orden, servicioId, origenNombre, destinoNombre });
  }
  return legs;
}
/** Text of a 400 or 409: text/plain, or a JSON string when the API negotiates JSON. Objects are never a reason. */
async function errorDetail(response: Response): Promise<{ motivo?: string; tramosParados?: TramoParadoDto[] }> {
  try {
    const text = (await response.text()).trim();
    const tramosParados = response.status === 409 && text.startsWith('{') ? standingLegsOf(text) : undefined;
    if (tramosParados) return { tramosParados };
    const value: unknown = text.startsWith('"') ? JSON.parse(text)
      : response.headers.get('content-type')?.startsWith('text/plain') && !/^[{[]/.test(text) ? text : undefined;
    return typeof value === 'string' && value ? { motivo: value.slice(0, maxReasonLength) } : {};
  } catch { return {}; }
}

const maxJwtLength = 4096;
/** Compact JWT shape only: three non-empty base64url segments. The payload is never decoded or trusted here. */
function jwtShape(value: unknown): value is string {
  return typeof value === 'string' && value.length <= maxJwtLength
    && /^[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+$/.test(value);
}
function expiry(value: unknown): number {
  if (typeof value !== 'string' || !/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{6}Z$/.test(value)) return NaN;
  const milliseconds = Date.parse(value);
  // Date.parse accepts impossible calendar days by rolling forward; reject them.
  if (!Number.isFinite(milliseconds) || new Date(milliseconds).toISOString() !== value.slice(0, 23) + 'Z') return NaN;
  return milliseconds;
}
function apiRoot(value?: string): string | undefined {
  try {
    if (!value || !/^https:\/\/[^/@\s\\?#]+\/?$/.test(value)) return undefined;
    const url = new URL(value);
    if (url.protocol !== 'https:' || !url.hostname || url.username || url.password) return undefined;
    // Configuration describes the API origin, not a route prefix.
    if (url.pathname !== '/') return undefined;
    return url.origin;
  } catch { return undefined; }
}

export class AuthenticationService implements IAuthenticationService {
  private root: string | undefined;
  private transport: typeof fetch;
  private clock: () => number;
  private timeoutMs: number;
  private token: string | undefined;
  private expiresAt = 0;
  private rol: RolIngreso | undefined;
  private identificadorUsuario: string | undefined;
  private authorizedActive = new Set<AbortController>();
  private logoutPending = false;
  private active: AbortController | undefined;
  private generation = 0;
  private registering = false;
  private recovering = false;

  constructor(url?: string, transport: typeof fetch = fetch, clock: () => number = Date.now, timeoutMs = 20000) {
    this.root = apiRoot(url);
    this.transport = transport;
    this.clock = clock;
    this.timeoutMs = timeoutMs;
  }

  getState(): SessionState {
    if (this.token && this.clock() >= this.expiresAt) this.discard();
    return { authenticated: this.token !== undefined && !this.logoutPending, logoutPending: this.logoutPending };
  }

  getRol(): RolIngreso | undefined {
    this.getState(); // applies expiry
    return this.token !== undefined && !this.logoutPending ? this.rol : undefined;
  }

  getIdentificadorUsuario(): string | undefined {
    this.getState();
    return this.token !== undefined && !this.logoutPending ? this.identificadorUsuario : undefined;
  }

  discard(): void {
    this.generation++;
    this.token = undefined;
    this.rol = undefined;
    this.identificadorUsuario = undefined;
    for (const controller of this.authorizedActive) controller.abort();
    this.authorizedActive.clear();
    this.expiresAt = 0;
    this.logoutPending = false;
    this.active?.abort();
    this.active = undefined;
  }

  async login(request: SolicitudIngresoDto): Promise<AuthenticationResult> {
    return this.perform('ingreso', request);
  }
  /** Anonymous sign-up. Independent of the session: it neither reads, writes nor clears the token. */
  async register(request: SolicitudRegistroDto): Promise<AuthenticationResult> {
    if (this.registering) return { outcome: 'busy', message: 'Hay una solicitud en curso.' };
    if (!this.root) return { outcome: 'configuration', message: configurationMessage };
    const messages = validateRegistration(request);
    if (messages.length) return { outcome: 'validation', message: messages.join(' ') };
    this.registering = true;
    const controller = new AbortController();
    let timer: ReturnType<typeof setTimeout> | undefined;
    let removeAbort = () => {};
    try {
      const interrupted = new Promise<never>((_, reject) => {
        const abort = () => reject(new Error('interrupted'));
        controller.signal.addEventListener('abort', abort, { once: true });
        removeAbort = () => controller.signal.removeEventListener('abort', abort);
        timer = setTimeout(() => controller.abort(), this.timeoutMs);
      });
      const exchange = async (): Promise<AuthenticationResult> => {
        // Only the three contract fields are sent, in a fixed order.
        const body = JSON.stringify({ nombre: request.nombre, correo: request.correo, contrasena: request.contrasena });
        const response = await this.transport(`${this.root}/api/autenticacion/registro`, {
          method: 'POST', headers: { 'Content-Type': 'application/json' }, body,
          credentials: 'omit', redirect: 'error', signal: controller.signal,
        });
        const status = response.status;
        if (response.redirected || (status >= 300 && status < 400)) return { ...invalid, status };
        if (status >= 500) return { outcome: 'server', message: 'La API no está disponible. Reintentá.', status };
        if (status !== 201 && status !== 400 && status !== 409) return { ...invalid, status };
        let payload: unknown;
        try { payload = await response.json(); } catch { return { ...invalid, status }; }
        if (status === 201) {
          return record(payload) && typeof payload.correo === 'string' && payload.rol === 'pasajero'
            ? { outcome: 'success', message: registrationSuccess, status } : { ...invalid, status };
        }
        if (status === 409) {
          return record(payload) && payload.codigo === duplicateEmailCode && typeof payload.mensaje === 'string' && payload.mensaje
            ? { outcome: 'conflict', message: payload.mensaje, status } : { ...invalid, status };
        }
        const errors = record(payload) && record(payload.errors) ? payload.errors : {};
        const known = [...new Set(Object.values(errors).flatMap(value =>
          Array.isArray(value) ? value.filter((message): message is string =>
            typeof message === 'string' && knownRegistrationValidation.includes(message)) : []))];
        return known.length ? { outcome: 'validation', message: known.join(' '), status } : { ...invalid, status };
      };
      return await Promise.race([exchange(), interrupted]);
    } catch {
      return { outcome: 'network', message: networkMessage };
    } finally {
      clearTimeout(timer);
      removeAbort();
      this.registering = false;
    }
  }
  /** Anonymous password reset request. Independent of the session, like register. */
  async requestRecovery(request: SolicitudRecuperacionDto): Promise<AuthenticationResult> {
    if (this.recovering) return { outcome: 'busy', message: 'Hay una solicitud en curso.' };
    if (!this.root) return { outcome: 'configuration', message: configurationMessage };
    const messages = validateRecovery(request);
    if (messages.length) return { outcome: 'validation', message: messages.join(' ') };
    this.recovering = true;
    const controller = new AbortController();
    let timer: ReturnType<typeof setTimeout> | undefined;
    let removeAbort = () => {};
    try {
      const interrupted = new Promise<never>((_, reject) => {
        const abort = () => reject(new Error('interrupted'));
        controller.signal.addEventListener('abort', abort, { once: true });
        removeAbort = () => controller.signal.removeEventListener('abort', abort);
        timer = setTimeout(() => controller.abort(), this.timeoutMs);
      });
      const exchange = async (): Promise<AuthenticationResult> => {
        const response = await this.transport(`${this.root}/api/autenticacion/recuperacion`, {
          method: 'POST', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ correo: request.correo }),
          credentials: 'omit', redirect: 'error', signal: controller.signal,
        });
        const status = response.status;
        if (response.redirected || (status >= 300 && status < 400)) return { ...invalid, status };
        const serverError: AuthenticationResult = { outcome: 'server', message: 'La API no está disponible. Reintentá.', status };
        if (status !== 202 && status !== 400 && status !== 503) return status >= 500 ? serverError : { ...invalid, status };
        let payload: unknown;
        try { payload = await response.json(); } catch { return status === 503 ? serverError : { ...invalid, status }; }
        if (status === 503) {
          // Disabled in this environment: retrying cannot help.
          return record(payload) && payload.codigo === recoveryUnavailableCode && typeof payload.mensaje === 'string' && payload.mensaje
            ? { outcome: 'denied', message: payload.mensaje, status } : serverError;
        }
        if (status === 202) {
          return record(payload) && typeof payload.mensaje === 'string' && payload.mensaje
            ? { outcome: 'success', message: payload.mensaje, status } : { ...invalid, status };
        }
        const errors = record(payload) && record(payload.errors) ? payload.errors : {};
        const known = [...new Set(Object.values(errors).flatMap(value =>
          Array.isArray(value) ? value.filter((message): message is string =>
            typeof message === 'string' && knownValidation.includes(message)) : []))];
        return known.length ? { outcome: 'validation', message: known.join(' '), status } : { ...invalid, status };
      };
      return await Promise.race([exchange(), interrupted]);
    } catch {
      return { outcome: 'network', message: networkMessage };
    } finally {
      clearTimeout(timer);
      removeAbort();
      this.recovering = false;
    }
  }
  async logout(): Promise<AuthenticationResult> {
    return this.perform('salida');
  }
  async checkPassenger(): Promise<AuthenticationResult> {
    return this.perform('prueba-pasajero');
  }

  async checkCollector(): Promise<AuthenticationResult> {
    return this.perform('prueba-cobrador');
  }

  /** Authenticated request; the Bearer token is attached here and never returned. */
  async authorizedRequest(request: AuthorizedRequest): Promise<AuthorizedResult> {
    if (!this.root) return { outcome: 'configuration' };
    const query = queryString(request.query);
    if (!/^\/api\/[A-Za-z0-9_/-]+$/.test(request.path) || request.path.includes('..') || query === undefined
      || (request.method !== 'GET' && request.method !== 'POST')) return { outcome: 'invalidRequest' };
    this.getState(); // applies expiry
    const token = this.token;
    if (!token || this.logoutPending) return { outcome: 'unauthenticated' };
    const controller = new AbortController();
    this.authorizedActive.add(controller);
    const generation = this.generation;
    const headers: Record<string, string> = { Accept: 'application/json', Authorization: `Bearer ${token}` };
    if (request.body !== undefined) headers['Content-Type'] = 'application/json';
    let timer: ReturnType<typeof setTimeout> | undefined;
    let removeAbort = () => {};
    try {
      // Bound both fetch and body consumption even when a transport ignores abort.
      const interrupted = new Promise<never>((_, reject) => {
        const abort = () => reject(new Error('interrupted'));
        controller.signal.addEventListener('abort', abort, { once: true });
        removeAbort = () => controller.signal.removeEventListener('abort', abort);
        timer = setTimeout(() => controller.abort(), this.timeoutMs);
      });
      const exchange = async (): Promise<AuthorizedResult> => {
        const response = await this.transport(`${this.root}${request.path}${query}`, {
          method: request.method, headers,
          ...(request.body !== undefined ? { body: JSON.stringify(request.body) } : {}),
          credentials: 'omit', redirect: 'error', signal: controller.signal,
        });
        if (generation !== this.generation || controller.signal.aborted) return { outcome: 'cancelled' };
        const status = response.status;
        if (response.redirected || (status >= 300 && status < 400)) return { outcome: 'invalidResponse', status };
        if (status === 401) {
          // Same semantics as the probes, but only for the credential this request used:
          // a late 401 from an old request must not clear a newer session.
          if (this.token === token) {
            this.token = undefined;
            this.rol = undefined;
            this.identificadorUsuario = undefined;
            this.logoutPending = false;
          }
          return { outcome: 'unauthenticated', status };
        }
        if (status === 400 || status === 409) {
          const detail = await errorDetail(response);
          if (generation !== this.generation || controller.signal.aborted) return { outcome: 'cancelled' };
          return { outcome: 'response', status, ...detail };
        }
        if (status !== 200 && status !== 201) return { outcome: 'response', status };
        let body: unknown;
        try { body = await response.json(); } catch { return { outcome: 'invalidResponse', status }; }
        if (generation !== this.generation || controller.signal.aborted) return { outcome: 'cancelled' };
        return { outcome: 'response', status, body };
      };
      const result = await Promise.race([exchange(), interrupted]);
      return generation === this.generation ? result : { outcome: 'cancelled' };
    } catch {
      return generation === this.generation ? { outcome: 'network' } : { outcome: 'cancelled' };
    } finally {
      clearTimeout(timer);
      removeAbort();
      this.authorizedActive.delete(controller);
    }
  }

  private async perform(operation: Operation, request?: SolicitudIngresoDto): Promise<AuthenticationResult> {
    if (this.active) return { outcome: 'busy', message: 'Hay una solicitud en curso.' };
    if (!this.root) return { outcome: 'configuration', message: 'Configurá EXPO_PUBLIC_API_URL con la raíz HTTPS de la API, sin credenciales, query ni fragmento.' };
    const state = this.getState();
    if (operation === 'ingreso') {
      if (state.authenticated || state.logoutPending) return { outcome: 'denied', message: 'Cerrá la sesión actual antes de ingresar.' };
      const messages: string[] = [];
      if (!request?.correo.trim()) messages.push(requiredEmail);
      if (!request?.contrasena.trim()) messages.push(requiredPassword);
      if (messages.length) return { outcome: 'validation', message: messages.join(' ') };
    } else if (!this.token || (operation !== 'salida' && this.logoutPending)) return { ...unauthenticated };

    const controller = new AbortController();
    this.active = controller;
    const generation = this.generation;
    const headers: Record<string, string> = operation === 'ingreso'
      ? { 'Content-Type': 'application/json' } : { Authorization: `Bearer ${this.token}` };
    if (operation === 'salida') this.logoutPending = true;
    let timer: ReturnType<typeof setTimeout> | undefined;
    let removeAbort = () => {};
    try {
      // Bound both fetch and body consumption even when a transport ignores abort.
      const interrupted = new Promise<never>((_, reject) => {
        const abort = () => reject(new Error('interrupted'));
        controller.signal.addEventListener('abort', abort, { once: true });
        removeAbort = () => controller.signal.removeEventListener('abort', abort);
        timer = setTimeout(() => controller.abort(), this.timeoutMs);
      });
      const exchange = async (): Promise<AuthenticationResult> => {
        const response = await this.transport(`${this.root}/api/autenticacion/${operation}`, {
          method: operation === 'ingreso' || operation === 'salida' ? 'POST' : 'GET',
          headers, ...(operation === 'ingreso' ? { body: JSON.stringify(request) } : {}),
          credentials: 'omit', redirect: 'error', signal: controller.signal,
        });
        if (generation !== this.generation || controller.signal.aborted) return { ...cancelled };
        const status = response.status;
        if (response.redirected || (status >= 300 && status < 400)) return { ...invalid, status };
        if (status === 401) {
          if (operation === 'ingreso') return {
            outcome: 'rejected', message: 'No se pudo ingresar con las credenciales proporcionadas.', status,
          };
          // Do not abort our own completed exchange.
          this.token = undefined;
          this.identificadorUsuario = undefined;
          this.logoutPending = false;
          return { ...unauthenticated, status };
        }
        if (status === 403) return { outcome: 'denied', message: 'Acceso denegado por la API.', status };
        if (status >= 500) return { outcome: 'server', message: 'La API no está disponible. Reintentá.', status };
        if (operation === 'salida') {
          if (status !== 204) return { ...invalid, status };
          this.token = undefined;
          this.rol = undefined;
          this.identificadorUsuario = undefined;
          this.logoutPending = false;
          return { outcome: 'success', message: 'Cierre de sesión confirmado.', status };
        }
        if (status !== 200 && status !== 400) return { ...invalid, status };
        let body: unknown;
        try { body = await response.json(); } catch { return { ...invalid, status }; }
        if (generation !== this.generation || controller.signal.aborted) return { ...cancelled };
        if (status === 400) {
          const errors = record(body) && record(body.errors) ? body.errors : {};
          const messages = [...new Set(Object.values(errors).flatMap(value =>
            Array.isArray(value) ? value.filter((message): message is string =>
              typeof message === 'string' && knownValidation.includes(message)) : []))];
          return messages.length ? { outcome: 'validation', message: messages.join(' '), status } : { ...invalid, status };
        }
        if (!validIdentity(body)) return { ...invalid, status };
        if (operation === 'ingreso') {
          const expiresAt = expiry(body.venceEnUtc);
          if (!jwtShape(body.token)
            || !Number.isFinite(expiresAt) || expiresAt <= this.clock()) return { ...invalid, status };
          this.token = body.token;
          this.expiresAt = expiresAt;
          this.rol = body.rol as RolIngreso;
          this.identificadorUsuario = body.identificadorUsuario as string;
        }
        return { outcome: 'success', message: operation === 'ingreso' ? 'Sesión confirmada.'
          : operation === 'prueba-cobrador' ? 'Acceso de cobrador confirmado por la API.' : 'Acceso de pasajero confirmado por la API.', status };
      };
      const result = await Promise.race([exchange(), interrupted]);
      if (generation !== this.generation) return { ...cancelled };
      if (operation === 'salida' && result.outcome !== 'success') return {
        ...result, message: `No se pudo confirmar el cierre de sesión. ${this.token ? 'Reintentá cerrar sesión.' : 'La sesión local ya no es válida; ingresá nuevamente.'}`,
      };
      return result;
    } catch {
      if (generation !== this.generation) return { ...cancelled };
      return { outcome: 'network', message: operation === 'salida'
        ? 'No se pudo confirmar el cierre de sesión. Revisá la conexión y reintentá cerrar sesión.'
        : 'No se pudo conectar con la API o se agotó el tiempo. Revisá la conexión y reintentá.' };
    } finally {
      clearTimeout(timer);
      removeAbort();
      if (this.active === controller) this.active = undefined;
    }
  }
}
