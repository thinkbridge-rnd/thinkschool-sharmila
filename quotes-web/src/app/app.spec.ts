import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { App } from './app';
import { API_BASE_URL } from './api.config';
import { AuthService } from './auth/auth.service';
import { authInterceptor } from './shared/http/auth.interceptor';
import { errorInterceptor } from './shared/http/error.interceptor';

describe('App', () => {
  let fixture: ComponentFixture<App>;
  let page: HTMLElement;
  let http: HttpTestingController;

  const find = <T extends HTMLElement>(selector: string) => page.querySelector<T>(selector);

  async function click(label: string): Promise<void> {
    const targets = Array.from(page.querySelectorAll<HTMLElement>('nav button'));
    targets.find((e) => e.textContent?.trim() === label)!.click();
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
    await fixture.whenStable();
  });

  afterEach(() => {
    page.remove();
    http.verify();
  });

  it('starts on the home view, without loading any quotes', () => {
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
    expect(fixture.componentInstance.view()).toBe('sign-in');
    expect(document.activeElement?.id).toBe('sign-in-email');

    await signIn();
    expect(fixture.componentInstance.view()).toBe('create');
    expect(document.activeElement?.id).toBe('quote-author');
  });

  it('Create (Signal Forms) also asks to sign in, then opens that form', async () => {
    await click('Create (Signal Forms)');
    expect(fixture.componentInstance.view()).toBe('sign-in');
    await signIn();
    expect(find('app-quote-create-signal')).not.toBeNull();
  });

  it('Sign out forgets the token and closes the create form', async () => {
    await click('Sign in');
    await signIn();
    await click('Sign out');
    expect(TestBed.inject(AuthService).isSignedIn()).toBe(false);
    expect(fixture.componentInstance.view()).toBe('home');
    await click('Create quote');
    expect(fixture.componentInstance.view()).toBe('sign-in');
  });

  it('expired token: signs in again in the same view and keeps the typed quote', async () => {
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
    expect(fixture.componentInstance.view()).toBe('create');
    expect(find('[role=alert]')?.textContent).toContain('expired');

    await signIn();
    expect(find('app-sign-in')).toBeNull();
    expect(find('[role=alert]')).toBeNull();
    expect(find<HTMLTextAreaElement>('#quote-text')!.value).toBe('Hello');
  });
});
