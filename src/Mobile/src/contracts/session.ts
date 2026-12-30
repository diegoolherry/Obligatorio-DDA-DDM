import type { TramoParadoDto } from './purchase';

export type AuthenticationOutcome = 'success' | 'validation' | 'rejected' | 'unauthenticated'
  | 'denied' | 'conflict' | 'configuration' | 'server' | 'network' | 'invalidResponse' | 'busy' | 'cancelled';

export interface AuthenticationResult {
  outcome: AuthenticationOutcome;
  message: string;
  status?: number;
}

// Deliberately contains neither token nor public identifier.
export interface SessionState {
  authenticated: boolean;
  logoutPending: boolean;
}

/** Request sent with the session credential, which the service never hands out. */
export interface AuthorizedRequest {
  method: 'GET' | 'POST';
  /** Path below the API origin, for example /api/ubicacion/servicios. */
  path: string;
  /** Optional query of non-negative integers (e.g. pagina, tamano); the session encodes it, the path never carries one. */
  query?: Record<string, number>;
  body?: unknown;
}

export type AuthorizedOutcome = 'response' | 'unauthenticated' | 'configuration' | 'network'
  | 'invalidResponse' | 'invalidRequest' | 'cancelled';

export interface AuthorizedResult {
  outcome: AuthorizedOutcome;
  /** HTTP status, present when the API answered. */
  status?: number;
  /** Parsed JSON body, only for 200 and 201 responses. */
  body?: unknown;
  /** Plain-text reason of a 400 or 409, trimmed and bounded; compare it, do not display it. */
  motivo?: string;
  /** FIN-048: legs of a 409 requiereViajarParado, validated and rebuilt; no other error body is exposed. */
  tramosParados?: TramoParadoDto[];
}
