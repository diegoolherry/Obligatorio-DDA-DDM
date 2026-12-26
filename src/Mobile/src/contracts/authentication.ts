export type RolIngreso = 'pasajero' | 'cobrador' | 'administrador';

export interface SolicitudIngresoDto {
  correo: string;
  contrasena: string;
}

export interface RespuestaIngresoDto {
  identificadorUsuario: string;
  rol: RolIngreso;
  /** JWT compacto (header.payload.firma); el cliente solo valida su forma, no decodifica el payload. */
  token: string;
  venceEnUtc: string;
}

export interface RespuestaErrorIngresoDto {
  codigo: string;
  mensaje: string;
}

/** Public passenger sign-up; the API ignores any other field and always assigns the passenger rol. */
export interface SolicitudRegistroDto {
  nombre: string;
  correo: string;
  contrasena: string;
}

/** Recovery link request; the password is changed on the Web. */
export interface SolicitudRecuperacionDto {
  correo: string;
}

/** 202 response: identical whether or not the account exists. */
export interface RespuestaRecuperacionDto {
  mensaje: string;
}

/** 201 response: no token and no session. */
export interface RespuestaRegistroDto {
  correo: string;
  rol: 'pasajero';
}
