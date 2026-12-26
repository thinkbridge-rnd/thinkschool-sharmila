import { Injectable, computed, inject, signal } from '@angular/core';
import { Subscription } from 'rxjs';
import { AppError } from '../shared/http/app-error';
import { QuoteService } from './quote.service';
import { QuoteListItem } from './quote.models';

export type LoadStatus = 'loading' | 'error' | 'success';

/** Quotes asked for per page. GET /api/quotes allows a size of 1..100. */
export const PAGE_SIZE = 10;

/**
 * The state of the quote list: signals + a service, no store library.
 *
 * providedIn: 'root' means one instance that lives as long as the app. The list component is
 * destroyed when a quote is opened, so state kept in the component would be lost. Here it stays.
 *
 * Only this service can change the state. The signals are private, and everyone else gets a
 * read-only version, so every change goes through load(), remove() or setSearchTerm().
 *
 * The page number is NOT kept here: the URL (?page=) owns it. A second copy could disagree
 * with the URL after a refresh or browser Back.
 */
@Injectable({ providedIn: 'root' })
export class QuotesStateService {
  private readonly quoteService = inject(QuoteService);

  // ---------- state: private and writable ----------
  private readonly _quotes = signal<readonly QuoteListItem[]>([]);
  private readonly _totalCount = signal(0);
  private readonly _searchTerm = signal('');
  private readonly _status = signal<LoadStatus>('loading');
  private readonly _errorMessage = signal('');
  /** The page that `quotes` belongs to; null = nothing has arrived yet. */
  private readonly _loadedPage = signal<number | null>(null);

  // ---------- what the components can read ----------
  readonly quotes = this._quotes.asReadonly();
  readonly totalCount = this._totalCount.asReadonly();
  readonly searchTerm = this._searchTerm.asReadonly();
  readonly status = this._status.asReadonly();
  readonly errorMessage = this._errorMessage.asReadonly();

  // ---------- derived state: never set by hand, so it can never be out of date ----------

  /** False before the first answer: totalCount is then only the starting 0, not a real count. */
  readonly hasLoaded = computed(() => this._loadedPage() !== null);

  /** At least 1, so an empty database still shows "Page 1 of 1". */
  readonly totalPages = computed(() => Math.max(1, Math.ceil(this._totalCount() / PAGE_SIZE)));

  /** Filters the quotes of the CURRENT page only, because the API has no search parameter. */
  readonly filteredQuotes = computed(() => {
    const term = this._searchTerm().trim().toLowerCase();
    const quotes = this._quotes();

    if (term === '') {
      return quotes;
    }

    return quotes.filter(
      (quote) =>
        quote.author.toLowerCase().includes(term) || quote.text.toLowerCase().includes(term),
    );
  });

  readonly visibleCount = computed(() => this.filteredQuotes().length);

  /** The request that is still running, so a newer one can cancel it. */
  private currentRequest?: Subscription;

  // ---------- the only ways to change the state ----------

  setSearchTerm(term: string): void {
    this._searchTerm.set(term);
  }

  /**
   * Takes a deleted quote off the list. Without this, going back to the list would show it
   * until the new answer arrives, because load() keeps the old list on the screen.
   */
  remove(id: number): void {
    if (this._quotes().some((quote) => quote.id === id)) {
      this._quotes.update((quotes) => quotes.filter((quote) => quote.id !== id));
      this._totalCount.update((count) => count - 1);
    }
  }

  /**
   * Loads one page from GET /api/quotes.
   * When this page is already on the screen (the user comes back from a quote), the old list
   * stays visible while the new answer is on its way. Any other page shows "loading", because
   * the quotes of page 1 must never appear under ?page=2.
   */
  load(page: number): void {
    // If the user clicks Next twice quickly, only the latest answer may fill the list.
    this.currentRequest?.unsubscribe();

    const isRefresh = this._status() === 'success' && this._loadedPage() === page;
    if (!isRefresh) {
      this._status.set('loading');
    }

    this.currentRequest = this.quoteService.getQuotes(page, PAGE_SIZE).subscribe({
      next: (result) => {
        this._quotes.set(result.items);
        this._totalCount.set(result.totalCount);
        this._loadedPage.set(page);
        this._status.set('success');
      },
      error: (error: AppError) => {
        this._errorMessage.set(describeError(error));
        this._status.set('error');
      },
    });
  }
}

function describeError(error: AppError): string {
  if (error.status === 0) {
    // The browser got no HTTP answer at all: the API is not running, or CORS blocked the call.
    return 'Cannot reach the Quotes API. Is it running on the configured URL, and does it allow this origin (CORS)?';
  }
  return error.message;
}
