import { TestBed } from '@angular/core/testing';
import { Subject } from 'rxjs';
import { AppError } from '../shared/http/app-error';
import { PagedResult, QuoteListItem } from './quote.models';
import { QuoteService } from './quote.service';
import { QuotesStateService } from './quotes-state.service';

function quote(id: number, author = `Author ${id}`, text = `Text ${id}`): QuoteListItem {
  return { id, author, text, createdAt: '2026-12-14T20:00:00Z', savedInCollections: 0 };
}

function result(page: number, items: QuoteListItem[], totalCount = 25): PagedResult<QuoteListItem> {
  return { items, page, size: 10, totalCount };
}

describe('QuotesStateService', () => {
  let state: QuotesStateService;
  /** Every call of getQuotes(), so a test decides when and in which order the answers arrive. */
  let requests: { page: number; size: number; answer: Subject<PagedResult<QuoteListItem>> }[];

  const ids = () => state.quotes().map((q) => q.id);

  beforeEach(() => {
    requests = [];
    const getQuotes = (page: number, size: number) => {
      const answer = new Subject<PagedResult<QuoteListItem>>();
      requests.push({ page, size, answer });
      return answer;
    };
    TestBed.configureTestingModule({
      providers: [{ provide: QuoteService, useValue: { getQuotes } }],
    });
    state = TestBed.inject(QuotesStateService);
  });

  it('starts empty, sends nothing by itself, and does not claim to have loaded', () => {
    expect(requests.length).toBe(0);
    expect(state.quotes()).toEqual([]);
    expect(state.hasLoaded()).toBe(false);
  });

  it('load() goes from loading to success', () => {
    state.load(2);
    expect(requests[0]).toMatchObject({ page: 2, size: 10 });
    expect(state.status()).toBe('loading');

    requests[0].answer.next(result(2, [quote(11)]));
    expect(state.status()).toBe('success');
    expect(ids()).toEqual([11]);
    expect(state.totalPages()).toBe(3);
    expect(state.hasLoaded()).toBe(true);
  });

  it('filteredQuotes follows both the quotes and the search term', () => {
    state.load(1);
    requests[0].answer.next(result(1, [quote(1, 'Ada', 'x'), quote(2, 'Alan', 'y')]));

    state.setSearchTerm('  ALAN ');
    expect(state.filteredQuotes().map((q) => q.id)).toEqual([2]);
    expect(state.visibleCount()).toBe(1);

    state.load(2);
    requests[1].answer.next(result(2, [quote(11, 'Grace', 'about Alan')]));
    expect(state.filteredQuotes().map((q) => q.id)).toEqual([11]);
  });

  it('loading the SAME page again keeps the list on the screen, then shows the new answer', () => {
    state.load(1);
    requests[0].answer.next(result(1, [quote(1)]));

    state.load(1);
    expect(state.status()).toBe('success');
    expect(ids()).toEqual([1]);

    requests[1].answer.next(result(1, [quote(1), quote(2)]));
    expect(ids()).toEqual([1, 2]);
  });

  it('loading ANOTHER page shows loading, never the old quotes under the new page number', () => {
    state.load(1);
    requests[0].answer.next(result(1, [quote(1)]));
    state.load(2);
    expect(state.status()).toBe('loading');
  });

  it('leaving while page 2 loads and coming back to page 1 does not show a stuck "loading"', () => {
    state.load(1);
    requests[0].answer.next(result(1, [quote(1)]));
    state.load(2); // no answer yet
    state.load(1);
    requests[2].answer.next(result(1, [quote(1)]));
    expect(state.status()).toBe('success');
    expect(ids()).toEqual([1]);
  });

  it('remove() takes a deleted quote off the list and lowers the count once', () => {
    state.load(1);
    requests[0].answer.next(result(1, [quote(1), quote(2)], 2));

    state.remove(1);
    state.remove(1); // already gone
    expect(ids()).toEqual([2]);
    expect(state.totalCount()).toBe(1);
  });

  it('RACE: a late answer for an old page is ignored', () => {
    state.load(1);
    state.load(2);
    expect(requests[0].answer.observed).toBe(false); // cancelled

    requests[1].answer.next(result(2, [quote(11)]));
    requests[0].answer.next(result(1, [quote(1)]));
    expect(ids()).toEqual([11]);
  });

  it('an error is shown, and loading again recovers', () => {
    state.load(1);
    requests[0].answer.error(new AppError(0, 'x'));
    expect(state.status()).toBe('error');
    expect(state.errorMessage()).toContain('Cannot reach the Quotes API');

    state.load(1);
    expect(state.status()).toBe('loading');
    requests[1].answer.next(result(1, [quote(1)]));
    expect(state.status()).toBe('success');
  });

  it('when the background reload fails, the error is shown instead of an old list', () => {
    state.load(1);
    requests[0].answer.next(result(1, [quote(1)]));
    state.load(1);
    requests[1].answer.error(new AppError(500, 'The API returned an error (500).'));
    expect(state.status()).toBe('error');
    expect(state.errorMessage()).toBe('The API returned an error (500).');
  });
});
