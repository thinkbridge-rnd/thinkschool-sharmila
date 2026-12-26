import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { App } from './app';
import { API_BASE_URL } from './api.config';
import { routes } from './app.routes';
import { AuthService } from './auth/auth.service';
import { authInterceptor } from './shared/http/auth.interceptor';
import { errorInterceptor } from './shared/http/error.interceptor';

describe('App', () => {
  let fixture: ComponentFixture<App>;
  let page: HTMLElement;
  let http: HttpTestingController;

  const url = () => TestBed.inject(Router).url;
  const find = <T extends HTMLElement>(selector: string) => page.querySelector<T>(selector);

  async function click(label: string): Promise<void> {
    const targets = Array.from(
      page.querySelectorAll<HTMLElement>('nav[aria-label=Main] :is(a, button)'),
    );
    targets.find((e) => e.textContent?.trim() === label)!.click();
    await fixture.whenStable();
  }

  /** Like typing a URL in the address bar. */
  async function open(path: string): Promise<void> {
    await TestBed.inject(Router).navigateByUrl(path);
    await fixture.whenStable();
  }

  function type(selector: string, value: string): void {
    const field = find<HTMLInputElement>(selector)!;
    field.value = value;
    field.dispatchEvent(new Event('input'));
  }

  async function signIn(): Promise<void> {
    type('#sign-in-email', 'ada@test.com');
    type('#sign-in-password', 'secret');
    find('app-sign-in button')!.click();
    await fixture.whenStable();
    http
      .expectOne('http://api.test/api/auth/login')
      .flush({ access_token: 't', refresh_token: 'r', expires_in: 900 });
    await fixture.whenStable();
  }

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [
        provideRouter(routes, withComponentInputBinding()),
        // Without retryInterceptor: it has its own tests, and here it would only add waiting.
        provideHttpClient(withInterceptors([errorInterceptor, authInterceptor])),
        provideHttpClientTesting(),
        { provide: API_BASE_URL, useValue: 'http://api.test' },
      ],
    }).compileComponents();

    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(App);
    page = fixture.nativeElement as HTMLElement;
    document.body.appendChild(page); // focus only works on elements inside the document
    await open('/');
  });

  afterEach(() => {
    page.remove();
    http.verify();
  });

  it('starts on the home page, without loading any quotes', () => {
    expect(find('main h1')?.textContent).toBe('Read and share quotes');
    http.expectNone(() => true);
  });

  it('Show quotes opens the list without a sign-in and marks the menu item', async () => {
    await click('Show quotes');
    http
      .expectOne((r) => r.url.endsWith('/api/quotes'))
      .flush({
        items: [],
        page: 1,
        size: 10,
        totalCount: 0,
      });
    expect(find('app-quote-list h1')?.textContent).toContain('Quotes');
    expect(find('nav [aria-current=page]')?.textContent?.trim()).toBe('Show quotes');
  });

  it('Create quote goes to sign-in first, then to the form', async () => {
    await click('Create quote');
    expect(url()).toBe('/sign-in?returnUrl=%2Fquotes%2Fnew');
    expect(document.activeElement?.id).toBe('sign-in-email');

    await signIn();
    expect(url()).toBe('/quotes/new');
    expect(document.activeElement?.id).toBe('quote-author');
  });

  it('Create (Signal Forms) also asks to sign in, then opens that form', async () => {
    await click('Create (Signal Forms)');
    expect(url()).toBe('/sign-in?returnUrl=%2Fquotes%2Fnew-signal');
    await signIn();
    expect(find('app-quote-create-signal')).not.toBeNull();
  });

  it('Sign out forgets the token and closes the create form', async () => {
    await click('Sign in');
    await signIn();
    await click('Sign out');

    // The API must cancel the refresh token that belongs to this sign-in.
    const logout = http.expectOne('http://api.test/api/auth/logout');
    expect(logout.request.method).toBe('POST');
    expect(logout.request.body).toEqual({ refresh_token: 'r' });
    expect(logout.request.keepalive).toBe(true);

    // Signed out BEFORE the API has answered.
    expect(TestBed.inject(AuthService).isSignedIn()).toBe(false);
    expect(url()).toBe('/');
    await click('Create quote');
    expect(url()).toBe('/sign-in?returnUrl=%2Fquotes%2Fnew');
  });

  it('Sign out also works when the API is down', async () => {
    await click('Sign in');
    await signIn();
    await click('Sign out');
    http
      .expectOne('http://api.test/api/auth/logout')
      .error(new ProgressEvent('error'), { status: 0 });
    await fixture.whenStable();
    expect(TestBed.inject(AuthService).isSignedIn()).toBe(false);
    expect(url()).toBe('/');
  });

  it('deletes a quote and goes back to the same page of the list, without that quote', async () => {
    const items = [1, 2].map((id) => ({
      id,
      author: `Author ${id}`,
      text: `Text ${id}`,
      createdAt: '2026-12-14T20:00:00',
      savedInCollections: 0,
    }));
    await click('Sign in');
    await signIn();
    await open('/quotes?page=2');
    http
      .expectOne((r) => r.url.endsWith('/api/quotes'))
      .flush({ items, page: 2, size: 10, totalCount: 12 });
    await fixture.whenStable();

    find('a.quote-link')!.click();
    await fixture.whenStable();
    http.expectOne('http://api.test/api/quotes/1').flush({ ...items[0], collections: [] });
    await fixture.whenStable();

    find('app-quote-detail button.danger')!.click();
    await fixture.whenStable();
    find('app-quote-detail .confirm button.danger')!.click();
    await fixture.whenStable();
    const request = http.expectOne('http://api.test/api/quotes/1');
    expect(request.request.method).toBe('DELETE');
    expect(request.request.headers.get('Authorization')).toBe('Bearer t');
    request.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    expect(url()).toBe('/quotes?page=2');
    // The list is loading again, and the deleted quote is already gone.
    expect(page.querySelectorAll('li.quote').length).toBe(1);
    expect(find('app-quote-list')?.textContent).not.toContain('Text 1');
    http
      .expectOne((r) => r.url.endsWith('/api/quotes'))
      .flush({ items: [items[1]], page: 2, size: 10, totalCount: 11 });
  });

  it('expired token: signs in again on the same page and keeps the typed quote', async () => {
    await click('Sign in');
    await signIn();
    type('#quote-author', 'Ada');
    type('#quote-text', 'Hello');
    find('app-quote-create button[type=submit]')!.click();
    await fixture.whenStable();
    http
      .expectOne((r) => r.url.endsWith('/api/quotes'))
      .flush(null, { status: 401, statusText: 'Unauthorized' });
    await fixture.whenStable();
    expect(url()).toBe('/quotes/new');
    expect(find('[role=alert]')?.textContent).toContain('expired');

    await signIn();
    expect(find('app-sign-in')).toBeNull();
    expect(find('[role=alert]')).toBeNull();
    expect(find<HTMLTextAreaElement>('#quote-text')!.value).toBe('Hello');
  });

  it('typing a protected URL while signed out also redirects to sign-in', async () => {
    await open('/quotes/new');
    expect(url()).toBe('/sign-in?returnUrl=%2Fquotes%2Fnew');
    expect(find('app-quote-create')).toBeNull();
  });

  it('/quotes/:id opens without a sign-in and asks the API for that id', async () => {
    await open('/quotes/7');
    http.expectOne('http://api.test/api/quotes/7').flush({
      id: 7,
      author: 'Ada',
      text: 'Seven',
      createdAt: '2026-12-14T20:00:00',
      collections: [],
    });
    await fixture.whenStable();
    expect(url()).toBe('/quotes/7');
    expect(find('app-quote-detail')?.textContent).toContain('Seven');
  });

  it('an unknown URL goes to the home page', async () => {
    await open('/no-such-page');
    expect(url()).toBe('/');
  });

  describe('old search text', () => {
    const search = () => find<HTMLInputElement>('app-quote-list input')!;

    /** Answers GET /api/quotes with one quote by Ada and one by Alan. */
    async function answerList(): Promise<void> {
      const items = ['Ada', 'Alan'].map((author, i) => ({
        id: i + 1,
        author,
        text: 'x',
        createdAt: '2026-12-14T20:00:00',
        savedInCollections: 0,
      }));
      http
        .expectOne((r) => r.url.endsWith('/api/quotes'))
        .flush({ items, page: 1, size: 10, totalCount: 2 });
      await fixture.whenStable();
    }

    beforeEach(async () => {
      await open('/quotes');
      await answerList();
      type('app-quote-list input', 'alan');
      await fixture.whenStable();
      expect(page.querySelectorAll('li.quote').length).toBe(1);
    });

    it('is cleared when the list is opened again from the menu', async () => {
      await open('/');
      await click('Show quotes');
      await answerList();
      expect(search().value).toBe('');
      expect(page.querySelectorAll('li.quote').length).toBe(2);
    });

    it('is cleared when "Show quotes" is clicked on the list itself', async () => {
      await click('Show quotes');
      expect(search().value).toBe('');
      expect(page.querySelectorAll('li.quote').length).toBe(2);
    });

    it('is cleared when the list is opened from the home page', async () => {
      await open('/');
      find('.card a[href="/quotes"]')!.click();
      await fixture.whenStable();
      await answerList();
      expect(search().value).toBe('');
    });
  });
});
