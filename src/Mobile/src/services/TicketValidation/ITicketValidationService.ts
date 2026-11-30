import type { ResultadoValidacionDto, TicketValidationResult } from '../../contracts/ticketValidation';

export interface ITicketValidationService {
  /**
   * Cobrador: asks the API to validate (and consume) a ticket or abono for the chosen service.
   * `idValidacion` identifies the scan: the caller generates it once and sends the same value on every retry.
   * A result is only returned when the server answered; any other outcome is a failure.
   */
  validate(qrOpaco: string, servicioId: string, idValidacion: string): Promise<TicketValidationResult<ResultadoValidacionDto>>;
}
