import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { QuoteDetailComponent } from './quote-detail.component';
import { API_BASE_URL } from '../api.config';
import { AuthService } from '../auth/auth.service';
import { QuoteDetails } from './quote.models';
import { authInterceptor } from '../shared/http/auth.interceptor';
import { errorInterceptor } from '../shared/http/error.interceptor';

const BASE_URL = 'http://api.test';

function details(id: number, text: string, collections: string[] = []): QuoteDetails {
  // No "Z", like the real API.
  return { id, author: `Author ${id}`, text, createdAt: '2026-12-14T20:00:00.123', collections };
}

describe('QuoteDetailComponent', () => {
  let fixture: ComponentFixture<QuoteDetailComponent>;
  let component: QuoteDetailComponent;
  let http: HttpTestingController;

  const text = () => (fixture.nativeElement as HTMLElement).textContent ?? '';
  const url = (id: number) => `${BASE_URL}/api/quotes/${id}`;

  /** What the router does for /quotes/:id. The URL holds text, so the id is a string. */
  async function openQuote(id: string): Promise<void> {
    fixture.componentRef.setInput('id', id);
    await fixture.whenStable();
  }

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [QuoteDetailComponent],
      providers: [
        provideRouter([]),
        // Without retryInterceptor: it has its own tests, and here it would only add waiting.
        provideHttpClient(withInterceptors([errorInterceptor, authInterceptor])),
        provideHttpClientTesting(),
        { provide: API_BASE_URL, useValue: BASE_URL },
      ],
    }).compileComponents();

    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(QuoteDetailComponent);
    component = fixture.componentInstance;
  });

  afterEach(() => http.verify());

  it('shows an error and sends no request when the id is not a number (/quotes/abc)', async () => {
    await openQuote('abc');
    expect(text()).toContain('This is not a valid quote link.');
    expect(text()).not.toContain('Try again');
    http.expectNone(() => true);
  });

  it('shows loading, then the quote with its collections', async () => {
    await openQuote('7');
    expect(component.loading()).toBe(true);
    expect(text()).toContain('Loading quote');

    http.expectOne(url(7)).flush(details(7, 'Stay hungry.', ['Favourites', 'Work']));
    await fixture.whenStable();

    expect(component.loading()).toBe(false);
    expect(text()).toContain('Stay hungry.');
    expect(text()).toContain('Collections (2)');
    expect(text()).toContain('Favourites');
    expect(text()).toContain('Work');
  });

  it('shows "Not in any collection yet" when collections is empty', async () => {
    await openQuote('3');
    http.expectOne(url(3)).flush(details(3, 'Alone.'));
    await fixture.whenStable();
    expect(text()).toContain('Collections (0)');
    expect(text()).toContain('Not in any collection yet.');
  });

  it('shows a clear message for a 404 (unknown or deleted quote)', async () => {
    await openQuote('999');
    http
      .expectOne(url(999))
      .flush({ title: 'Quote not found' }, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();
    expect(component.error()).toBe('Quote #999 was not found. It may have been deleted.');
    expect(component.quote()).toBeNull();
    expect(text()).not.toContain('Try again'); // it would only give the same 404
  });

  it('still works after an error: the next id loads normally', async () => {
    await openQuote('1');
    http.expectOne(url(1)).error(new ProgressEvent('error'), { status: 0 });
    await fixture.whenStable();
    expect(text()).toContain('Cannot reach the Quotes API');

    await openQuote('2');
    http.expectOne(url(2)).flush(details(2, 'Second'));
    await fixture.whenStable();
    expect(component.error()).toBeNull();
    expect(text()).toContain('Second');
  });

  it('RACE: a late answer for an old id never replaces the newer one', async () => {
    await openQuote('1');
    const first = http.expectOne(url(1));

    await openQuote('2'); // another id before #1 has answered
    const second = http.expectOne(url(2));

    // switchMap cancelled the request for #1.
    expect(first.cancelled).toBe(true);

    second.flush(details(2, 'Quote two'));
    await fixture.whenStable();
    expect(component.quote()?.id).toBe(2);
    expect(text()).toContain('Quote two');
    expect(text()).not.toContain('Quote one');
  });

  it('clears the old quote immediately when the id changes', async () => {
    await openQuote('1');
    http.expectOne(url(1)).flush(details(1, 'Quote one'));
    await fixture.whenStable();

    await openQuote('2');
    expect(component.quote()).toBeNull();
    expect(text()).not.toContain('Quote one');
    http.expectOne(url(2)).flush(details(2, 'Quote two'));
    await fixture.whenStable();
  });

  it('Try again re-sends the request for the same quote after an error', async () => {
    await openQuote('5');
    http.expectOne(url(5)).error(new ProgressEvent('error'), { status: 0 });
    await fixture.whenStable();

    // Opening the same id again would NOT help: a signal set to the same value notifies nobody.
    await openQuote('5');
    http.expectNone(url(5));

    const tryAgain = Array.from(
      (fixture.nativeElement as HTMLElement).querySelectorAll('button'),
    ).find((b) => b.textContent?.trim() === 'Try again') as HTMLButtonElement;
    tryAgain.click();
    await fixture.whenStable();
    expect(text()).toContain('Loading quote');

    http.expectOne(url(5)).flush(details(5, 'Five'));
    await fixture.whenStable();
    expect(text()).toContain('Five');
    expect(component.error()).toBeNull();
  });

  describe('delete', () => {
    const button = (label: string) =>
      Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('button')).find(
        (b) => b.textContent?.trim() === label,
      );

    async function click(label: string): Promise<void> {
      button(label)!.click();
      await fixture.whenStable();
    }

    async function openSignedIn(id: number): Promise<void> {
      TestBed.inject(AuthService).login({ email: 'a@b.c', password: 'x' }).subscribe();
      http
        .expectOne(`${BASE_URL}/api/auth/login`)
        .flush({ access_token: 't', refresh_token: 'r', expires_in: 900 });
      await openQuote(`${id}`);
      http.expectOne(url(id)).flush(details(id, `Text ${id}`));
      await fixture.whenStable();
    }

    /** Clicks through the question and answers the DELETE with an error. */
    async function deleteFails(id: number, status: number): Promise<void> {
      await openSignedIn(id);
      await click('Delete quote');
      await click('Yes, delete');
      http.expectOne(url(id)).flush(null, { status, statusText: 'x' });
      await fixture.whenStable();
    }

    it('shows no button to a visitor who is not signed in', async () => {
      await openQuote('1');
      http.expectOne(url(1)).flush(details(1, 'x'));
      await fixture.whenStable();
      expect(button('Delete quote')).toBeUndefined();
    });

    it('asks first, and Cancel sends nothing', async () => {
      await openSignedIn(1);
      await click('Delete quote');
      expect(text()).toContain('Delete this quote?');
      http.expectNone(url(1));

      await click('Cancel');
      expect(text()).not.toContain('Delete this quote?');
      expect(button('Delete quote')).toBeDefined();
      http.expectNone(url(1));
    });

    it('a second click while deleting sends no second request', async () => {
      await openSignedIn(1);
      await click('Delete quote');
      await click('Yes, delete');
      expect(text()).toContain('Deleting…');
      component.confirmDelete();
      http.expectOne(url(1)).flush(null, { status: 403, statusText: 'x' });
    });

    it('403: explains it and keeps the quote', async () => {
      await deleteFails(1, 403);
      expect(text()).toContain('You can only delete your own quotes.');
      expect(text()).toContain('Text 1');
      expect(button('Delete quote')).toBeDefined();
    });

    it('401: signs out and offers a sign-in that comes back to this quote', async () => {
      await deleteFails(1, 401);
      expect(text()).toContain('Your sign-in has expired.');
      expect(button('Delete quote')).toBeUndefined();
      const link = (fixture.nativeElement as HTMLElement).querySelector('[role=alert] a');
      expect(link?.getAttribute('href')).toBe('/sign-in?returnUrl=%2Fquotes%2F1');
    });

    it('404: says the quote was already deleted and hides it', async () => {
      await deleteFails(1, 404);
      expect(text()).toContain('This quote was already deleted.');
      expect(text()).not.toContain('Text 1');
      expect(button('Try again')).toBeUndefined();
    });

    it('500: the user can try again', async () => {
      await deleteFails(1, 500);
      expect(text()).toContain('could not be deleted (error 500)');
      expect(button('Delete quote')).toBeDefined();
    });

    it('another quote opened while deleting: no error of the old quote on the new one', async () => {
      await openSignedIn(1);
      await click('Delete quote');
      await click('Yes, delete');
      const request = http.expectOne(url(1));

      await openQuote('2');
      http.expectOne(url(2)).flush(details(2, 'Text 2'));
      expect(request.cancelled).toBe(false); // the user said yes, so it goes on

      request.flush(null, { status: 403, statusText: 'x' });
      await fixture.whenStable();
      expect(text()).toContain('Text 2');
      expect(text()).not.toContain('You can only delete');
    });
  });

  it('has a link back to the list', async () => {
    await openQuote('1');
    http.expectOne(url(1)).flush(details(1, 'x'));
    const back = (fixture.nativeElement as HTMLElement).querySelector('a.back');
    expect(back?.getAttribute('href')).toBe('/quotes');
  });
});
