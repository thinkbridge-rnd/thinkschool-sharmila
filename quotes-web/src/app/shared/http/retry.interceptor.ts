import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { retry, throwError, timer } from 'rxjs';

/** Retries after the first try, so a request is sent at most 4 times. */
export const MAX_RETRIES = 3;
export const FIRST_DELAY_MS = 500;

/**
 * Sends a failed GET again after 0.5s, 1s and 2s (backoff: each wait is twice as long).
 * Only GET: repeating it changes nothing on the server. A repeated POST could save the
 * same quote twice when the first one worked but its answer was lost.
 */
export const retryInterceptor: HttpInterceptorFn = (request, next) => {
  if (request.method !== 'GET') {
    return next(request);
  }

  return next(request).pipe(
    retry({
      count: MAX_RETRIES,
      delay: (error: unknown, retryNumber) =>
        isTemporary(error)
          ? timer(FIRST_DELAY_MS * 2 ** (retryNumber - 1))
          : throwError(() => error),
    }),
  );
};

/** No answer (0) or a server error (5xx) can go away. A 4xx gives the same answer every time. */
function isTemporary(error: unknown): boolean {
  return error instanceof HttpErrorResponse && (error.status === 0 || error.status >= 500);
}
