import { Injectable, computed, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { EMPTY, Observable, catchError, map, tap } from 'rxjs';
import { API_BASE_URL } from '../api.config';
import { LoginRequest, LoginResponse } from './auth.models';

/**
 * Signs the user in and out, and holds the tokens.
 * They live ONLY in memory, never in localStorage, where any script on the page could read
 * them. The cost: refreshing the page signs the user out.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(API_BASE_URL);

  private readonly token = signal<string | null>(null);
  /** Lasts 7 days. Kept only so signOut() can tell the API which one to cancel. */
  private refreshToken: string | null = null;

  readonly accessToken = this.token.asReadonly();
  readonly isSignedIn = computed(() => this.token() !== null);

  /** POST /api/auth/login. Returns 401 for a wrong email or password. */
  login(request: LoginRequest): Observable<void> {
    return this.http.post<LoginResponse>(`${this.baseUrl}/api/auth/login`, request).pipe(
      tap((response) => {
        this.token.set(response.access_token);
        this.refreshToken = response.refresh_token;
      }),
      map(() => undefined),
    );
  }

  /**
   * Signs out here at once, and POST /api/auth/logout cancels the refresh token in the API.
   * Nobody waits for that answer: if the API is down, the user is still signed out on this page.
   * The access token cannot be cancelled; it stops working by itself after at most 15 minutes.
   */
  signOut(): void {
    const refreshToken = this.refreshToken;
    this.clearToken();

    if (refreshToken !== null) {
      this.http
        .post(
          `${this.baseUrl}/api/auth/logout`,
          { refresh_token: refreshToken },
          // keepalive: the browser still sends it when the user closes the tab right away.
          { keepalive: true },
        )
        .pipe(catchError(() => EMPTY))
        .subscribe();
    }
  }

  /** Forgets the tokens, e.g. after the API answered 401 because the access token expired. */
  clearToken(): void {
    this.token.set(null);
    this.refreshToken = null;
  }
}
