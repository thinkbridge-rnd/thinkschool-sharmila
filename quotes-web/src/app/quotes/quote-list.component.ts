import { Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Subscription } from 'rxjs';
import { QuoteService } from './quote.service';
import { QuoteListItem } from './quote.models';
import { QuoteDetailComponent } from './quote-detail.component';

type LoadStatus = 'loading' | 'error' | 'success';

/**
 * Shows one page of quotes from GET /api/quotes, with a search box and paging.
 * Clicking a quote shows its details (GET /api/quotes/{id}) in QuoteDetailComponent.
 * Standalone: it lists what it uses in `imports`; there is no NgModule.
 */
@Component({
  selector: 'app-quote-list',
  imports: [DatePipe, QuoteDetailComponent],
  templateUrl: './quote-list.component.html',
  styleUrl: './quote-list.component.css',
})
export class QuoteListComponent {
  private readonly quoteService = inject(QuoteService);
  private readonly destroyRef = inject(DestroyRef);

  /** Number of quotes asked for per page (the API allows 1..100). */
  readonly pageSize = 10;

  // ---------- state: signals ----------

  /** SIGNAL 1: the quotes of the current page, as returned by the API. */
  readonly quotes = signal<QuoteListItem[]>([]);

  /** SIGNAL 2: what the user typed in the search box. */
  readonly searchTerm = signal('');

  readonly status = signal<LoadStatus>('loading');
  readonly errorMessage = signal('');
  readonly page = signal(1);
  readonly totalCount = signal(0);

  /**
   * False until the first page has arrived. Before that, totalCount is only the starting value 0,
   * not a real count, so the paging text must not show "Page 1 of 1 (0 quotes)".
   */
  readonly hasLoaded = signal(false);

  /** The quote shown in the detail panel; null = nothing selected. */
  readonly selectedId = signal<number | null>(null);

  // ---------- derived state: computed ----------

  /**
   * Derived from the TWO signals above (quotes + searchTerm).
   * It is recalculated only when one of them changes, and only when something reads it.
   * Note: it filters the quotes of the CURRENT page only, because the API has no search parameter.
   */
  readonly filteredQuotes = computed(() => {
    const term = this.searchTerm().trim().toLowerCase();
    const quotes = this.quotes();

    if (term === '') {
      return quotes;
    }

    return quotes.filter(
      (quote) =>
        quote.author.toLowerCase().includes(term) || quote.text.toLowerCase().includes(term),
    );
  });

  readonly visibleCount = computed(() => this.filteredQuotes().length);

  /** At least 1, so an empty database still shows "Page 1 of 1". */
  readonly totalPages = computed(() =>
    Math.max(1, Math.ceil(this.totalCount() / this.pageSize)),
  );

  readonly isFirstPage = computed(() => this.page() <= 1);
  readonly isLastPage = computed(() => this.page() >= this.totalPages());

  /** The request that is still running, so a newer page request can cancel it. */
  private currentRequest?: Subscription;

  constructor() {
    // effect() is for SIDE EFFECTS: doing something outside the signal world (here: writing to
    // the console) when a signal changes. computed() must stay pure and return a value, so it is
    // the wrong tool for logging. The effect runs once at start, then every time searchTerm changes.
    effect(() => {
      console.log(`[QuoteList] searchTerm changed to "${this.searchTerm()}"`);
    });

    // Cancel a request that is still running when the component is destroyed.
    this.destroyRef.onDestroy(() => this.currentRequest?.unsubscribe());

    this.loadPage(1);
  }

  onSearch(event: Event): void {
    this.searchTerm.set((event.target as HTMLInputElement).value);
  }

  select(id: number): void {
    this.selectedId.set(id);
  }

  clearSelection(): void {
    this.selectedId.set(null);
  }

  previousPage(): void {
    if (!this.isFirstPage()) {
      this.loadPage(this.page() - 1);
    }
  }

  nextPage(): void {
    if (!this.isLastPage()) {
      this.loadPage(this.page() + 1);
    }
  }

  retry(): void {
    this.loadPage(this.page());
  }

  private loadPage(page: number): void {
    // If the user clicks Next twice quickly, only the latest answer may fill the list.
    this.currentRequest?.unsubscribe();

    this.status.set('loading');
    this.errorMessage.set('');

    this.currentRequest = this.quoteService.getQuotes(page, this.pageSize).subscribe({
      next: (result) => {
        // Setting signals is what tells zoneless Angular to re-render this component.
        this.quotes.set(result.items);
        this.page.set(result.page);
        this.totalCount.set(result.totalCount);
        this.hasLoaded.set(true);
        this.status.set('success');
      },
      error: (error: HttpErrorResponse) => {
        this.errorMessage.set(describeError(error));
        this.status.set('error');
      },
    });
  }
}

function describeError(error: HttpErrorResponse): string {
  if (error.status === 0) {
    // The browser got no HTTP answer at all: the API is not running, or CORS blocked the call.
    return 'Cannot reach the Quotes API. Is it running on the configured URL, and does it allow this origin (CORS)?';
  }
  if (error.status === 400) {
    return 'The API rejected the paging values (page must be 1 or more, size 1 to 100).';
  }
  return `The API returned an error (${error.status}). Please try again.`;
}
