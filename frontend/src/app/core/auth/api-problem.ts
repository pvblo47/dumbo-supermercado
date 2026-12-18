import { HttpErrorResponse } from '@angular/common/http';
import { TimeoutError } from 'rxjs';
import { ApiProblem, FieldErrors } from './account.model';

const CONNECTION_MESSAGE = 'No pudimos conectar con el servidor. Intenta nuevamente en unos minutos.';

export function toApiProblem(error: unknown): ApiProblem {
  if (error instanceof TimeoutError) return problem('El servidor tardó demasiado en responder.');
  if (!(error instanceof HttpErrorResponse)) return problem('Ocurrió un error inesperado. Intenta nuevamente.');

  const body = error.error;
  if (error.status === 0 || error.status >= 500 || body === null || typeof body !== 'object') {
    if (error.status === 429) return problem('Hiciste demasiados intentos. Espera un momento y vuelve a probar.');
    return problem(CONNECTION_MESSAGE);
  }
  return {
    message: typeof body.title === 'string' ? body.title : 'Revisa los datos e intenta nuevamente.',
    code: typeof body.code === 'string' ? body.code : null,
    fieldErrors: (body.errors && typeof body.errors === 'object' ? body.errors : {}) as FieldErrors,
  };
}

function problem(message: string): ApiProblem {
  return { message, code: null, fieldErrors: {} };
}
