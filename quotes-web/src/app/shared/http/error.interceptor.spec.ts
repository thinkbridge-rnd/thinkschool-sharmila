import { TestBed } from '@angular/core/testing';
import { HttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { appConfig } from '../../app.config';
import { AppError } from './app-error';

const URL = 'http://localhost:5000/api/quotes';

/** Uses the providers of the REAL app.config.ts, so the interceptor order is tested too. */
describe('errorInterceptor', () => {
  let http: HttpTestingController;
  let error: unknown;

  function answer(status: number, body: object | string | null): AppError {
    TestBed.inject(HttpClient)
      .get(URL)
      .subscribe({ error: (e: unknown) => (error = e) });
    http.expectOne(URL).flush(body, { status, statusText: 'Error' });
    expect(error).toBeInstanceOf(AppError);
    return error as AppError;
  }

  beforeEach(() => {
    vi.useFakeTimers();
    error = undefined;
    TestBed.configureTestingModule({
      providers: [...appConfig.providers, provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    http.verify();
    vi.useRealTimers();
  });

  it('400: keeps the field errors and uses them as the message', () => {
    // The same body that QuotesContractTests pins for GET /api/quotes?page=0
    const result = answer(400, {
      title: 'One or more validation errors occurred.',
      status: 400,
      errors: { page: ['Page must be 1 or greater.'] },
    });
    expect(result.status).toBe(400);
    expect(result.message).toBe('Page must be 1 or greater.');
    expect(result.fieldErrors).toEqual({ page: ['Page must be 1 or greater.'] });
  });

  it('404: uses the detail of the ProblemDetails', () => {
    const result = answer(404, { title: 'Quote not found', detail: 'No quote exists with id 9.' });
    expect(result.message).toBe('No quote exists with id 9.');
    expect(result.fieldErrors).toEqual({});
  });

  it.each([
    [401, 'Please sign in and try again.'],
    [403, 'Your account is not allowed to do this.'],
  ])('%i with an empty body still gets a friendly message', (status, message) => {
    expect(answer(status, null).message).toBe(message);
  });

  it('does not break on a body that is not ProblemDetails', () => {
    expect(answer(404, '<html>Not Found</html>').message).toContain('error (404)');
    expect(answer(400, { errors: 'oops' }).fieldErrors).toEqual({});
  });

  it('5xx: gives one AppError after all retries, without the details of the server', () => {
    TestBed.inject(HttpClient)
      .get(URL)
      .subscribe({ error: (e: unknown) => (error = e) });

    for (const delay of [500, 1000, 2000, 0]) {
      expect(error).toBeUndefined();
      http
        .expectOne(URL)
        .flush({ detail: 'SQL login failed' }, { status: 500, statusText: 'Error' });
      vi.advanceTimersByTime(delay);
    }

    expect(error).toBeInstanceOf(AppError);
    expect((error as AppError).message).toBe('The API returned an error (500). Please try again.');
  });
});
