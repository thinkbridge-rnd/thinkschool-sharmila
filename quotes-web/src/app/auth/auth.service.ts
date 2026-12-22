import { Injectable, computed, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, map, tap } from 'rxjs';
import { API_BASE_URL } from '../api.config';
import { LoginRequest, LoginResponse } from './auth.models';

/**
 * Signs the user in and holds the access token.
 * The token lives ONLY in memory (a signal), never in localStorage, where any script on the
 * page could read it. The cost: refreshing the page signs the user out.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(API_BASE_URL);

  private readonly token = signal<string | null>(null);

  readonly accessToken = this.token.asReadonly();
  readonly isSignedIn = computed(() => this.token() !== null);

  /** POST /api/auth/login. Returns 401 for a wrong email or password. */
  login(request: LoginRequest): Observable<void> {
    return this.http.post<LoginResponse>(`${this.baseUrl}/api/auth/login`, request).pipe(
      tap((response) => this.token.set(response.access_token)),
      map(() => undefined),
    );
  }

  /** Forgets the token, e.g. after the API answered 401 because it expired. */
  clearToken(): void {
    this.token.set(null);
  }
}
