import { TestBed } from '@angular/core/testing';
import {
  HttpClient,
  HttpErrorResponse,
  provideHttpClient,
  withInterceptors,
} from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { retryInterceptor } from './retry.interceptor';

const URL = 'http://api.test/api/quotes';

describe('retryInterceptor', () => {
  let client: HttpClient;
  let http: HttpTestingController;

  const fail = (status: number) => http.expectOne(URL).flush(null, { status, statusText: 'Error' });

  beforeEach(() => {
    vi.useFakeTimers(); // the test moves the clock itself instead of really waiting
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([retryInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    client = TestBed.inject(HttpClient);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    http.verify(); // fails if a request was sent that the test did not expect
    vi.useRealTimers();
  });

  it('retries a GET after 0.5s, 1s and 2s, then gives up with the last error', () => {
    let error: HttpErrorResponse | undefined;
    client.get(URL).subscribe({ error: (e: HttpErrorResponse) => (error = e) });

    fail(503);
    for (const delay of [500, 1000, 2000]) {
      vi.advanceTimersByTime(delay - 1);
      http.expectNone(URL); // not too early
      vi.advanceTimersByTime(1);
      expect(error).toBeUndefined();
      fail(503);
    }

    vi.advanceTimersByTime(60_000);
    http.expectNone(URL);
    expect(error?.status).toBe(503);
  });

  it('returns the data when a retry works, also after a network error', () => {
    let result: unknown;
    client.get(URL).subscribe((value) => (result = value));

    http.expectOne(URL).error(new ProgressEvent('error'));
    vi.advanceTimersByTime(500);
    http.expectOne(URL).flush({ ok: true });
    expect(result).toEqual({ ok: true });
  });

  it.each([400, 401, 403, 404])('does not retry a GET that failed with %i', (status) => {
    let error: HttpErrorResponse | undefined;
    client.get(URL).subscribe({ error: (e: HttpErrorResponse) => (error = e) });
    fail(status);
    expect(error?.status).toBe(status);
    vi.advanceTimersByTime(60_000);
  });

  it.each(['POST', 'PUT', 'PATCH', 'DELETE'])('never retries a %s', (method) => {
    let error: HttpErrorResponse | undefined;
    client.request(method, URL).subscribe({ error: (e: HttpErrorResponse) => (error = e) });
    fail(503);
    expect(error?.status).toBe(503);
    vi.advanceTimersByTime(60_000);
  });

  it('stops retrying when the caller cancels, e.g. the user leaves the page', () => {
    const subscription = client.get(URL).subscribe();
    fail(503);
    subscription.unsubscribe();
    vi.advanceTimersByTime(60_000);
  });
});
