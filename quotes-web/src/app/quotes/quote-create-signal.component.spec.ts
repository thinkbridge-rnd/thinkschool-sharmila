import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { API_BASE_URL } from '../api.config';
import { AuthService } from '../auth/auth.service';
import { QuoteCreateSignalComponent } from './quote-create-signal.component';
import { authInterceptor } from '../shared/http/auth.interceptor';
import { errorInterceptor } from '../shared/http/error.interceptor';

const BASE_URL = 'http://api.test';
const QUOTES_URL = `${BASE_URL}/api/quotes`;

describe('QuoteCreateSignalComponent', () => {
  let fixture: ComponentFixture<QuoteCreateSignalComponent>;
  let http: HttpTestingController;
  let page: HTMLElement;

  const author = () => page.querySelector<HTMLInputElement>('#signal-author')!;
  const text = () => page.querySelector<HTMLTextAreaElement>('#signal-text')!;
  const errorOf = (field: HTMLElement) => {
    const id = field.getAttribute('aria-describedby');
    return id ? page.querySelector(`#${id}`)?.textContent : null;
  };

  /** submit() is based on promises, so let those finish before waiting for the render. */
  async function settle(): Promise<void> {
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
  }

  function type(field: HTMLInputElement | HTMLTextAreaElement, value: string): void {
    field.value = value;
    field.dispatchEvent(new Event('input'));
  }

  async function submit(): Promise<void> {
    page.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    await settle();
  }

  function signIn(): void {
    TestBed.inject(AuthService).login({ email: 'a@b.c', password: 'x' }).subscribe();
    http
      .expectOne(`${BASE_URL}/api/auth/login`)
      .flush({ access_token: 'token-1', refresh_token: 'r', expires_in: 900 });
  }

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [QuoteCreateSignalComponent],
      providers: [
        // Without retryInterceptor: it has its own tests, and here it would only add waiting.
        provideHttpClient(withInterceptors([errorInterceptor, authInterceptor])),
        provideHttpClientTesting(),
        { provide: API_BASE_URL, useValue: BASE_URL },
      ],
    }).compileComponents();

    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(QuoteCreateSignalComponent);
    page = fixture.nativeElement as HTMLElement;
    document.body.appendChild(page); // focus only works on elements inside the document
    await settle();
    signIn();
  });

  afterEach(() => {
    page.remove();
    http.verify();
  });

  it('goes from pristine to dirty to touched, and back after a save', async () => {
    const state = () => page.querySelector('.form-state')!.textContent;
    expect(state()).toContain('Author: pristine, untouched, invalid');
    type(author(), 'Ada');
    await settle();
    expect(state()).toContain('Author: dirty, untouched, valid');
    author().dispatchEvent(new Event('blur'));
    await settle();
    expect(state()).toContain('Author: dirty, touched, valid');

    type(text(), 'Hello');
    await submit();
    http.expectOne(QUOTES_URL).flush({ id: 1, author: 'Ada', text: 'Hello' });
    await settle();
    expect(state()).toContain('Author: pristine, untouched, invalid');
  });

  it('starts without errors and has a label for every field', () => {
    for (const field of [author(), text()]) {
      expect(page.querySelector(`label[for="${field.id}"]`)).not.toBeNull();
      expect(field.hasAttribute('aria-invalid')).toBe(false);
      expect(field.hasAttribute('aria-describedby')).toBe(false);
    }
  });

  it('empty submit: shows both errors, focuses author and sends nothing', async () => {
    await submit();
    expect(author().getAttribute('aria-invalid')).toBe('true');
    expect(errorOf(author())).toBe('Author is required.');
    expect(errorOf(text())).toBe('Quote text is required.');
    expect(document.activeElement).toBe(author());
    http.expectNone(QUOTES_URL);
  });

  it('focuses the text field when only the text is wrong', async () => {
    type(author(), 'Ada');
    await submit();
    expect(document.activeElement).toBe(text());
  });

  it('shows the error when the user leaves an empty field', async () => {
    author().dispatchEvent(new Event('blur'));
    await settle();
    expect(errorOf(author())).toBe('Author is required.');
    expect(errorOf(text())).toBeNull();
  });

  it('treats a value with only spaces as empty, like the API', async () => {
    type(author(), '   ');
    type(text(), ' \n ');
    await submit();
    expect(errorOf(author())).toBe('Author is required.');
    expect(errorOf(text())).toBe('Quote text is required.');
    http.expectNone(QUOTES_URL);
  });

  it('rejects 201 and 1001 characters', async () => {
    type(author(), 'a'.repeat(201));
    type(text(), 't'.repeat(1001));
    await submit();
    expect(errorOf(author())).toContain('at most 200 characters');
    expect(errorOf(text())).toContain('at most 1000 characters');
    http.expectNone(QUOTES_URL);
  });

  it('accepts 200 and 1000 characters, sends them trimmed and with the token', async () => {
    type(author(), `  ${'a'.repeat(200)}  `);
    type(text(), ` ${'t'.repeat(1000)} `);
    await submit();

    const request = http.expectOne(QUOTES_URL);
    expect(request.request.method).toBe('POST');
    expect(request.request.headers.get('Authorization')).toBe('Bearer token-1');
    expect(request.request.body).toEqual({ author: 'a'.repeat(200), text: 't'.repeat(1000) });
    request.flush({ id: 1, author: '', text: '' });
  });

  it('shows Saving, blocks a second submit, then reports the id and clears the form', async () => {
    type(author(), 'Ada');
    type(text(), 'Hello');
    await submit();
    const status = page.querySelector('[role=status]')!;
    expect(status.textContent).toBe('Saving…');

    await submit();
    const request = http.expectOne(QUOTES_URL); // fails if there were two
    request.flush({ id: 42, author: 'Ada', text: 'Hello' }, { status: 201, statusText: 'Created' });
    await settle();

    expect(status.textContent).toBe('Quote #42 was saved.');
    expect(author().value).toBe('');
    expect(errorOf(author())).toBeNull();
  });

  it('400: shows the API message under its field, focuses it, and clears it on edit', async () => {
    type(author(), 'Ada');
    type(text(), 'Hello');
    await submit();
    http
      .expectOne(QUOTES_URL)
      .flush({ errors: { text: ['Bad text.'] } }, { status: 400, statusText: 'Bad Request' });
    await settle();

    expect(errorOf(text())).toBe('Bad text.');
    expect(errorOf(author())).toBeNull();
    expect(document.activeElement).toBe(text());
    expect(text().value).toBe('Hello');

    type(text(), 'Hello again');
    await settle();
    expect(errorOf(text())).toBeNull();
  });

  it('400: an old API error does not block the next submit', async () => {
    type(author(), 'Ada');
    type(text(), 'Hello');
    await submit();
    http
      .expectOne(QUOTES_URL)
      .flush({ errors: { text: ['Bad text.'] } }, { status: 400, statusText: 'Bad Request' });
    await settle();

    type(author(), 'Grace'); // the user edits the OTHER field
    await submit();
    http.expectOne(QUOTES_URL).flush({ id: 2, author: 'Grace', text: 'Hello' });
  });

  it.each([
    [0, 'Cannot reach'],
    [401, 'sign-in has expired'],
    [403, 'not allowed'],
    [500, 'was not saved'],
  ])('status %i: shows a general alert and keeps the text', async (status, message) => {
    type(author(), 'Ada');
    type(text(), 'Hello');
    await submit();
    const request = http.expectOne(QUOTES_URL);
    if (status === 0) {
      request.error(new ProgressEvent('error'));
    } else {
      request.flush(null, { status, statusText: 'Error' });
    }
    await settle();

    expect(page.querySelector('[role=alert]')?.textContent).toContain(message);
    expect(text().value).toBe('Hello');
    expect(TestBed.inject(AuthService).isSignedIn()).toBe(status !== 401);
  });

  it('asks to sign in, without calling the API, when there is no token', async () => {
    TestBed.inject(AuthService).clearToken();
    type(author(), 'Ada');
    type(text(), 'Hello');
    await submit();
    expect(page.querySelector('[role=alert]')?.textContent).toContain('sign in first');
    http.expectNone(QUOTES_URL);
  });
});
