import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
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

function page(items: QuoteListItem[], pageNumber = 1, totalCount = items.length): PagedResult<QuoteListItem> {
  return { items, page: pageNumber, size: 10, totalCount };
}

describe('QuoteListComponent', () => {
  let fixture: ComponentFixture<QuoteListComponent>;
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
      imports: [QuoteListComponent],
      providers: [
        // Without retryInterceptor: it has its own tests, and here it would only add waiting.
        provideHttpClient(withInterceptors([errorInterceptor, authInterceptor])),
        provideHttpClientTesting(),
        { provide: API_BASE_URL, useValue: BASE_URL },
      ],
    }).compileComponents();

    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(QuoteListComponent);
    component = fixture.componentInstance;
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
    expect(new Date(component.quotes()[0].createdAt).toISOString()).toBe('2026-12-14T20:00:00.123Z');
  });

  it('shows "No quotes yet" when the API returns an empty list', async () => {
    await respond(page([], 1, 0));
    expect(text()).toContain('No quotes yet.');
    expect(listItems().length).toBe(0);
    expect(text()).toContain('Page 1 of 1');
  });

  it('recomputes filteredQuotes when searchTerm changes', async () => {
    await respond(page([quote(1, 'Ada Lovelace', 'Imagination'), quote(2, 'Alan Turing', 'Machines')]));
    expect(component.visibleCount()).toBe(2);

    component.searchTerm.set('TURING'); // case-insensitive, matches the author
    await fixture.whenStable();
    expect(component.visibleCount()).toBe(1);
    expect(listItems().length).toBe(1);
    expect(text()).toContain('Alan Turing');

    component.searchTerm.set('imagin'); // matches the text
    await fixture.whenStable();
    expect(component.filteredQuotes().map((q) => q.id)).toEqual([1]);
  });

  it('recomputes filteredQuotes when quotes change (new page) with the same searchTerm', async () => {
    await respond(page([quote(1, 'Ada', 'a')], 1, 11));
    component.searchTerm.set('ada');
    await fixture.whenStable();
    expect(component.visibleCount()).toBe(1);

    button('Next').click();
    await respond(page([quote(11, 'Grace Hopper', 'b')], 2, 11), 2);

    expect(component.visibleCount()).toBe(0);
    expect(text()).toContain('No quotes match your search "ada"');
  });

  it('typing in the search box updates the searchTerm signal', async () => {
    await respond(page([quote(1, 'Ada', 'a'), quote(2, 'Alan', 'b')]));
    const input = (fixture.nativeElement as HTMLElement).querySelector('input') as HTMLInputElement;

    input.value = 'alan';
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();

    expect(component.searchTerm()).toBe('alan');
    expect(listItems().length).toBe(1);
  });

  it('disables Previous on the first page and Next on the last page', async () => {
    await respond(page([quote(1, 'A', 'a')], 1, 15)); // 15 quotes, size 10 -> 2 pages
    expect(button('Previous').disabled).toBe(true);
    expect(button('Next').disabled).toBe(false);

    button('Next').click();
    await respond(page([quote(11, 'B', 'b')], 2, 15), 2);
    expect(text()).toContain('Page 2 of 2');
    expect(button('Previous').disabled).toBe(false);
    expect(button('Next').disabled).toBe(true);
  });

  it('shows a clear error when the API cannot be reached, and Try again reloads', async () => {
    const req = http.expectOne((r) => r.url === `${BASE_URL}/api/quotes`);
    req.error(new ProgressEvent('error'), { status: 0 });
    await fixture.whenStable();

    expect(component.status()).toBe('error');
    expect(text()).toContain('Cannot reach the Quotes API');

    button('Try again').click();
    await fixture.whenStable();
    expect(text()).toContain('Loading quotes');
    await respond(page([quote(1, 'A', 'a')]));
    expect(component.status()).toBe('success');
  });

  it('clicking a quote loads its details from GET /api/quotes/{id}', async () => {
    await respond(page([quote(1, 'Ada', 'a'), quote(2, 'Alan', 'b')]));

    ((fixture.nativeElement as HTMLElement).querySelectorAll('button.quote-button')[1] as HTMLButtonElement).click();
    await fixture.whenStable();
    expect(component.selectedId()).toBe(2);

    http
      .expectOne(`${BASE_URL}/api/quotes/2`)
      .flush({ id: 2, author: 'Alan', text: 'b', createdAt: '2026-12-14T20:00:00.123', collections: ['Work'] });
    await fixture.whenStable();
    expect(text()).toContain('Collections (1)');
    expect(text()).toContain('Work');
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
