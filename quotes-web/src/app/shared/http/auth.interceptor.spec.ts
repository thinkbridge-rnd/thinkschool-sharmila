import { TestBed } from '@angular/core/testing';
import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { API_BASE_URL } from '../../api.config';
import { AuthService } from '../../auth/auth.service';
import { authInterceptor } from './auth.interceptor';

const BASE_URL = 'http://api.test';

describe('authInterceptor', () => {
  let client: HttpClient;
  let http: HttpTestingController;

  /** Sends a GET and returns the Authorization header it had (null = none). */
  function headerFor(url: string): string | null {
    client.get(url).subscribe();
    const request = http.expectOne(url);
    request.flush({});
    return request.request.headers.get('Authorization');
  }

  function signIn(): void {
    TestBed.inject(AuthService).login({ email: 'a@b.c', password: 'x' }).subscribe();
    http
      .expectOne(`${BASE_URL}/api/auth/login`)
      .flush({ access_token: 'token-1', refresh_token: 'r', expires_in: 900 });
  }

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        { provide: API_BASE_URL, useValue: BASE_URL },
      ],
    });
    client = TestBed.inject(HttpClient);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('adds the token to calls to our API', () => {
    signIn();
    expect(headerFor(`${BASE_URL}/api/quotes`)).toBe('Bearer token-1');
  });

  it('adds nothing when the user is not signed in, or has signed out', () => {
    expect(headerFor(`${BASE_URL}/api/quotes`)).toBeNull();
    signIn();
    TestBed.inject(AuthService).clearToken();
    expect(headerFor(`${BASE_URL}/api/quotes`)).toBeNull();
  });

  it.each(['https://example.com/api/quotes', 'http://api.test.evil.com/api/quotes'])(
    'never sends the token to another website: %s',
    (url) => {
      signIn();
      expect(headerFor(url)).toBeNull();
    },
  );

  it('does not add the token to the auth endpoints', () => {
    signIn();
    expect(headerFor(`${BASE_URL}/api/auth/login`)).toBeNull();
  });
});
