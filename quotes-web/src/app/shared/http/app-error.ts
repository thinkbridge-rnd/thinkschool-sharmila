import { HttpErrorResponse } from '@angular/common/http';

/**
 * The one error type the components see for a failed API call.
 * errorInterceptor creates it, so no component has to know what ProblemDetails looks like.
 */
export class AppError extends Error {
  override readonly name = 'AppError';

  constructor(
    /** HTTP status; 0 = no answer at all (API not running, or blocked by CORS). */
    readonly status: number,
    /** Friendly text that can be shown to the user as it is. */
    message: string,
    /** Messages per field of a validation 400, e.g. { text: ["..."] }. Empty for other errors. */
    readonly fieldErrors: Record<string, string[]> = {},
  ) {
    super(message);
  }
}

/** Turns a failed response (ProblemDetails, or an empty body) into an AppError. */
export function toAppError(response: HttpErrorResponse): AppError {
  const { status } = response;

  if (status === 0) {
    return new AppError(status, 'Cannot reach the Quotes API. Is it running?');
  }

  // Only a 4xx explains what the USER can fix. The body of a 5xx is never shown.
  if (status >= 400 && status < 500) {
    const problem = asObject(response.error);
    const fieldErrors = readFieldErrors(problem['errors']);
    const message =
      Object.values(fieldErrors).flat().join(' ') ||
      asText(problem['detail']) ||
      asText(problem['title']) ||
      defaultMessage(status);
    return new AppError(status, message, fieldErrors);
  }

  return new AppError(status, defaultMessage(status));
}

/** For answers without a body: the API sends 401 and 403 from the token check like that. */
function defaultMessage(status: number): string {
  switch (status) {
    case 401:
      return 'Please sign in and try again.';
    case 403:
      return 'Your account is not allowed to do this.';
    default:
      return `The API returned an error (${status}). Please try again.`;
  }
}

// The body comes from outside the app and can be anything (null, text, HTML from a proxy),
// so every part is checked before it is used.

function asObject(value: unknown): Record<string, unknown> {
  return typeof value === 'object' && value !== null ? (value as Record<string, unknown>) : {};
}

function asText(value: unknown): string {
  return typeof value === 'string' ? value : '';
}

function readFieldErrors(value: unknown): Record<string, string[]> {
  const result: Record<string, string[]> = {};
  for (const [field, messages] of Object.entries(asObject(value))) {
    if (Array.isArray(messages)) {
      result[field] = messages.filter((message) => typeof message === 'string');
    }
  }
  return result;
}
