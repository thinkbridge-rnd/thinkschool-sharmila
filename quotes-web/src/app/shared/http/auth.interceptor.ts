import { inject } from '@angular/core';
import { HttpInterceptorFn } from '@angular/common/http';
import { API_BASE_URL } from '../../api.config';
import { AuthService } from '../../auth/auth.service';

/**
 * Adds "Authorization: Bearer <token>" when the user is signed in.
 * Only for our own API: any other website would receive the token and could use it.
 * Not for /api/auth/...: signing in does not need a token.
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const baseUrl = inject(API_BASE_URL);
  const token = inject(AuthService).accessToken();

  // The "/" matters: without it, http://localhost:5000.evil.com would match too.
  const isOurApi = request.url.startsWith(`${baseUrl}/`);
  const isAuthCall = request.url.startsWith(`${baseUrl}/api/auth/`);

  if (token === null || !isOurApi || isAuthCall) {
    return next(request);
  }

  // Requests are immutable, so the header goes on a copy.
  return next(request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }));
};
