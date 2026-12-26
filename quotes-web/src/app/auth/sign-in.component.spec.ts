import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { API_BASE_URL } from '../api.config';
import { AuthService } from './auth.service';
import { SignInComponent } from './sign-in.component';
import { authInterceptor } from '../shared/http/auth.interceptor';
import { errorInterceptor } from '../shared/http/error.interceptor';

const LOGIN_URL = 'http://api.test/api/auth/login';

describe('SignInComponent', () => {
  let fixture: ComponentFixture<SignInComponent>;
  let http: HttpTestingController;
  let page: HTMLElement;

  const email = () => page.querySelector<HTMLInputElement>('#sign-in-email')!;
  const password = () => page.querySelector<HTMLInputElement>('#sign-in-password')!;

  function type(field: HTMLInputElement, value: string): void {
    field.value = value;
    field.dispatchEvent(new Event('input'));
  }

  async function submit(): Promise<void> {
    page.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    await fixture.whenStable();
  }

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [SignInComponent],
      providers: [
        // Without retryInterceptor: it has its own tests, and here it would only add waiting.
        provideHttpClient(withInterceptors([errorInterceptor, authInterceptor])),
        provideHttpClientTesting(),
        { provide: API_BASE_URL, useValue: 'http://api.test' },
      ],
    }).compileComponents();

    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(SignInComponent);
    page = fixture.nativeElement as HTMLElement;
    document.body.appendChild(page);
    await fixture.whenStable();
  });

  afterEach(() => {
    page.remove();
    http.verify();
  });

  it('empty submit: links the errors, focuses email and sends nothing', async () => {
    await submit();
    for (const field of [email(), password()]) {
      expect(field.getAttribute('aria-invalid')).toBe('true');
      const errorId = field.getAttribute('aria-describedby')!;
      expect(page.querySelector(`#${errorId}`)?.textContent).toContain('is required.');
    }
    expect(document.activeElement).toBe(email());
    http.expectNone(LOGIN_URL);
  });

  it('keeps the token after a correct sign-in and tells the parent', async () => {
    let signedIn = false;
    fixture.componentInstance.signedIn.subscribe(() => (signedIn = true));
    type(email(), ' ada@test.com ');
    type(password(), ' secret ');
    await submit();
    const request = http.expectOne(LOGIN_URL);
    expect(request.request.body).toEqual({ email: 'ada@test.com', password: ' secret ' });
    request.flush({ access_token: 'token-1', refresh_token: 'r', expires_in: 900 });
    await fixture.whenStable();

    expect(TestBed.inject(AuthService).accessToken()).toBe('token-1');
    expect(signedIn).toBe(true);
    expect(password().value).toBe('');
  });

  it('shows an alert for a wrong password and stays signed out', async () => {
    type(email(), 'ada@test.com');
    type(password(), 'wrong');
    await submit();
    http.expectOne(LOGIN_URL).flush(null, { status: 401, statusText: 'Unauthorized' });
    await fixture.whenStable();

    expect(page.querySelector('[role=alert]')?.textContent).toBe('Wrong email or password.');
    expect(TestBed.inject(AuthService).isSignedIn()).toBe(false);
  });

  it('asks to wait after too many attempts', async () => {
    type(email(), 'ada@test.com');
    type(password(), 'wrong');
    await submit();
    http.expectOne(LOGIN_URL).flush(null, { status: 429, statusText: 'Too Many Requests' });
    await fixture.whenStable();

    expect(page.querySelector('[role=alert]')?.textContent).toBe(
      'Too many attempts. Please wait one minute and try again.',
    );
  });
});
