import { Component, DestroyRef, computed, effect, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { DatePipe } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { AppError } from '../shared/http/app-error';
import { QuoteService } from './quote.service';
import { QuoteListItem } from './quote.models';

type LoadStatus = 'loading' | 'error' | 'success';

/**
 * The page /quotes. Shows one page of quotes from GET /api/quotes, with a search box and paging.
 * Each quote is a link to /quotes/:id (QuoteDetailComponent).
 * Standalone: it lists what it uses in `imports`; there is no NgModule.
 */
@Component({
  selector: 'app-quote-list',
  imports: [DatePipe, RouterLink],
  templateUrl: './quote-list.component.html',
  styleUrl: './quote-list.component.css',
})
export class QuoteListComponent {
  private readonly quoteService = inject(QuoteService);
  private readonly router = inject(Router);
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

  /**
   * The page number from the URL (/quotes?page=3), set by the router. It is in the URL because
   * this component is destroyed when a quote is opened: coming back must show the same page.
   */
  readonly page = input(1, { transform: toPageNumber });

  readonly totalCount = signal(0);

  /**
   * False until the first page has arrived. Before that, totalCount is only the starting value 0,
   * not a real count, so the paging text must not show "Page 1 of 1 (0 quotes)".
   */
  readonly hasLoaded = signal(false);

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

    // Loads the first page, and again every time ?page= changes (also with browser Back).
    toObservable(this.page)
      .pipe(takeUntilDestroyed())
      .subscribe((page) => this.loadPage(page));
  }

  onSearch(event: Event): void {
    this.searchTerm.set((event.target as HTMLInputElement).value);
  }

  previousPage(): void {
    if (!this.isFirstPage()) {
      // min(): from ?page=999 go to the last real page, not to 998.
      this.goToPage(Math.min(this.page() - 1, this.totalPages()));
    }
  }

  nextPage(): void {
    if (!this.isLastPage()) {
      this.goToPage(this.page() + 1);
    }
  }

  retry(): void {
    this.loadPage(this.page());
  }

  /** Only changes the URL; the new `page` input then loads the quotes. */
  private goToPage(page: number): void {
    void this.router.navigate(['/quotes'], { queryParams: { page } });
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
        this.totalCount.set(result.totalCount);
        this.hasLoaded.set(true);
        this.status.set('success');
      },
      error: (error: AppError) => {
        this.errorMessage.set(describeError(error));
        this.status.set('error');
      },
    });
  }
}

/** ?page= can be missing or anything the user typed; everything invalid means page 1. */
function toPageNumber(value: unknown): number {
  const page = Number(value);
  return Number.isInteger(page) && page >= 1 ? page : 1;
}

function describeError(error: AppError): string {
  if (error.status === 0) {
    // The browser got no HTTP answer at all: the API is not running, or CORS blocked the call.
    return 'Cannot reach the Quotes API. Is it running on the configured URL, and does it allow this origin (CORS)?';
  }
  return error.message;
}
