import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { QuoteListComponent } from './quote-list.component';
import { API_BASE_URL } from '../api.config';
import { PagedResult, QuoteListItem } from './quote.models';
import { authInterceptor } from '../shared/http/auth.interceptor';
import { errorInterceptor } from '../shared/http/error.interceptor';

const BASE_URL = 'http://api.test';

function quote(id: number, author: string, text: string, savedInCollections = 0): QuoteListItem {
  // No "Z": the real API sends createdAt like this (see quote.service.ts).
  return { id, author, text, createdAt: '2026-12-14T20:00:00.123', savedInCollections };
}

function page(
  items: QuoteListItem[],
  pageNumber = 1,
  totalCount = items.length,
): PagedResult<QuoteListItem> {
  return { items, page: pageNumber, size: 10, totalCount };
}

/** Stands in for the detail page: opening it destroys the list. */
@Component({ template: '' })
class OtherPage {}

describe('QuoteListComponent', () => {
  let fixture: RouterTestingHarness['fixture'];
  let component: QuoteListComponent;
  let http: HttpTestingController;

  const text = () => (fixture.nativeElement as HTMLElement).textContent ?? '';
  const listItems = () => (fixture.nativeElement as HTMLElement).querySelectorAll('li.quote');
  const button = (label: string) =>
    Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('button')).find(
      (b) => b.textContent?.trim() === label,
    ) as HTMLButtonElement;

  /** Answers the pending GET /api/quotes request and waits for zoneless change detection. */
  async function respond(body: PagedResult<QuoteListItem>, expectedPage = 1): Promise<void> {
    const req = http.expectOne(
      (r) => r.url === `${BASE_URL}/api/quotes` && r.params.get('page') === String(expectedPage),
    );
    expect(req.request.method).toBe('GET');
    expect(req.request.params.get('size')).toBe('10');
    req.flush(body);
    await fixture.whenStable();
  }

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      providers: [
        // A real router, because the page number is in the URL.
        provideRouter(
          [
            { path: 'quotes', component: QuoteListComponent },
            { path: 'quotes/:id', component: OtherPage },
          ],
          withComponentInputBinding(),
        ),
        // Without retryInterceptor: it has its own tests, and here it would only add waiting.
        provideHttpClient(withInterceptors([errorInterceptor, authInterceptor])),
        provideHttpClientTesting(),
        { provide: API_BASE_URL, useValue: BASE_URL },
      ],
    }).compileComponents();

    http = TestBed.inject(HttpTestingController);
    const harness = await RouterTestingHarness.create();
    fixture = harness.fixture;
    component = await harness.navigateByUrl('/quotes', QuoteListComponent);
    await fixture.whenStable();
  });

  afterEach(() => http.verify());

  it('shows the loading state while the request is running', async () => {
    expect(text()).toContain('Loading quotes');
    await respond(page([]));
  });

  it('does not show a fake "Page 1 of 1 (0 quotes)" before the first page has loaded', async () => {
    expect(text()).not.toContain('Page 1 of 1');

    const req = http.expectOne((r) => r.url === `${BASE_URL}/api/quotes`);
    req.error(new ProgressEvent('error'), { status: 0 });
    await fixture.whenStable();
    expect(text()).not.toContain('(0 quotes)');

    button('Try again').click();
    await respond(page([quote(1, 'A', 'a')], 1, 50035));
    expect(text()).toContain('Page 1 of 5004 (50035 quotes)');
  });

  it('renders author, text, date and savedInCollections from the real field names', async () => {
    await respond(page([quote(1, 'Ada Lovelace', 'Imagination is the discovering faculty.', 2)]));

    expect(listItems().length).toBe(1);
    expect(text()).toContain('Ada Lovelace');
    expect(text()).toContain('Imagination is the discovering faculty.');
    expect(text()).toContain('Saved in 2 collections');
    expect(text()).toContain('Showing 1 of 1 quotes');
  });

  it('reads createdAt as UTC even though the API sends it without "Z"', async () => {
    await respond(page([quote(1, 'A', 'x')]));
    // 20:00 UTC on 14 Dec, written as a UTC date, is what the component must hold.
    expect(new Date(component.state.quotes()[0].createdAt).toISOString()).toBe(
      '2026-12-14T20:00:00.123Z',
    );
  });

  it('shows "No quotes yet" when the API returns an empty list', async () => {
    await respond(page([], 1, 0));
    expect(text()).toContain('No quotes yet.');
    expect(listItems().length).toBe(0);
    expect(text()).toContain('Page 1 of 1');
  });

  it('recomputes filteredQuotes when searchTerm changes', async () => {
    await respond(
      page([quote(1, 'Ada Lovelace', 'Imagination'), quote(2, 'Alan Turing', 'Machines')]),
    );
    expect(component.state.visibleCount()).toBe(2);

    component.state.setSearchTerm('TURING'); // case-insensitive, matches the author
    await fixture.whenStable();
    expect(component.state.visibleCount()).toBe(1);
    expect(listItems().length).toBe(1);
    expect(text()).toContain('Alan Turing');

    component.state.setSearchTerm('imagin'); // matches the text
    await fixture.whenStable();
    expect(component.state.filteredQuotes().map((q) => q.id)).toEqual([1]);
  });

  it('recomputes filteredQuotes when quotes change (new page) with the same searchTerm', async () => {
    await respond(page([quote(1, 'Ada', 'a')], 1, 11));
    component.state.setSearchTerm('ada');
    await fixture.whenStable();
    expect(component.state.visibleCount()).toBe(1);

    button('Next').click();
    await fixture.whenStable();
    await respond(page([quote(11, 'Grace Hopper', 'b')], 2, 11), 2);

    expect(component.state.visibleCount()).toBe(0);
    expect(text()).toContain('No quotes match your search "ada"');
  });

  it('typing in the search box updates the searchTerm signal', async () => {
    await respond(page([quote(1, 'Ada', 'a'), quote(2, 'Alan', 'b')]));
    const input = (fixture.nativeElement as HTMLElement).querySelector('input') as HTMLInputElement;

    input.value = 'alan';
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();

    expect(component.state.searchTerm()).toBe('alan');
    expect(listItems().length).toBe(1);
  });

  it('disables Previous on the first page and Next on the last page', async () => {
    await respond(page([quote(1, 'A', 'a')], 1, 15)); // 15 quotes, size 10 -> 2 pages
    expect(button('Previous').disabled).toBe(true);
    expect(button('Next').disabled).toBe(false);

    button('Next').click();
    await fixture.whenStable();
    await respond(page([quote(11, 'B', 'b')], 2, 15), 2);
    expect(text()).toContain('Page 2 of 2');
    expect(button('Previous').disabled).toBe(false);
    expect(button('Next').disabled).toBe(true);
  });

  it('shows a clear error when the API cannot be reached, and Try again reloads', async () => {
    const req = http.expectOne((r) => r.url === `${BASE_URL}/api/quotes`);
    req.error(new ProgressEvent('error'), { status: 0 });
    await fixture.whenStable();

    expect(component.state.status()).toBe('error');
    expect(text()).toContain('Cannot reach the Quotes API');

    button('Try again').click();
    await fixture.whenStable();
    expect(text()).toContain('Loading quotes');
    await respond(page([quote(1, 'A', 'a')]));
    expect(component.state.status()).toBe('success');
  });

  it('each quote is a link to its own page and keeps ?page= for the way back', async () => {
    await respond(page([quote(1, 'Ada', 'a')], 1, 15));
    button('Next').click();
    await fixture.whenStable();
    await respond(page([quote(11, 'Alan', 'b')], 2, 15), 2);

    const link = (fixture.nativeElement as HTMLElement).querySelector('a.quote-link');
    expect(link?.getAttribute('href')).toBe('/quotes/11?page=2');
  });

  it('opening a quote and coming back keeps the search text and shows the list at once', async () => {
    await respond(page([quote(1, 'Ada', 'a'), quote(2, 'Alan', 'b')]));
    component.state.setSearchTerm('alan');

    const router = TestBed.inject(Router);
    await router.navigateByUrl('/quotes/2');
    await fixture.whenStable();
    expect(listItems().length).toBe(0); // the list component is gone

    await router.navigateByUrl('/quotes');
    await fixture.whenStable();
    // The new answer has not arrived yet.
    const input = (fixture.nativeElement as HTMLElement).querySelector('input');
    expect(input?.value).toBe('alan');
    expect(listItems().length).toBe(1);
    expect(text()).not.toContain('Loading quotes');

    await respond(page([quote(1, 'Ada', 'a'), quote(2, 'Alan', 'b (edited)')]));
    expect(text()).toContain('b (edited)');
  });

  it('loads the page that is in the URL (refresh, browser Back)', async () => {
    await respond(page([quote(1, 'A', 'a')], 1, 25));
    await TestBed.inject(Router).navigateByUrl('/quotes?page=3');
    await fixture.whenStable();
    await respond(page([quote(21, 'C', 'c')], 3, 25), 3);
    expect(text()).toContain('Page 3 of 3');
  });

  it('a page after the last one says so, and Previous goes to the last real page', async () => {
    await respond(page([quote(1, 'A', 'a')], 1, 15));
    await TestBed.inject(Router).navigateByUrl('/quotes?page=99');
    await fixture.whenStable();
    await respond(page([], 99, 15), 99);
    expect(text()).toContain('There are no quotes on this page.');

    button('Previous').click();
    await fixture.whenStable();
    await respond(page([quote(11, 'B', 'b')], 2, 15), 2);
  });

  it('an invalid ?page= in the URL means page 1', async () => {
    await respond(page([quote(1, 'A', 'a')]));
    for (const value of ['abc', '-1', '0', '1.5']) {
      await TestBed.inject(Router).navigateByUrl(`/quotes?page=${value}`);
      await fixture.whenStable();
      expect(component.page()).toBe(1);
    }
  });

  it('shows the message of the API for a 400', async () => {
    const req = http.expectOne((r) => r.url === `${BASE_URL}/api/quotes`);
    req.flush(
      {
        title: 'One or more validation errors occurred.',
        errors: { page: ['Page must be 1 or greater.'] },
      },
      { status: 400, statusText: 'Bad Request' },
    );
    await fixture.whenStable();
    expect(text()).toContain('Page must be 1 or greater.');
  });
});
