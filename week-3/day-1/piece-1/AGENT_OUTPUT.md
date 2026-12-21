/quotes-web/src/app/quotes/quote-list.component.ts :

```ts
import { Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Subscription } from 'rxjs';
import { QuoteService } from './quote.service';
import { QuoteListItem } from './quote.models';

type LoadStatus = 'loading' | 'error' | 'success';

/**
 * Shows one page of quotes from GET /api/quotes, with a search box and paging.
 * Standalone: it lists what it uses in `imports`; there is no NgModule.
 */
@Component({
  selector: 'app-quote-list',
  imports: [DatePipe],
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
```

/quotes-web/src/app/quotes/quote-list.component.html :

```html
<section class="quote-list">
  <h1>Quotes</h1>

  <label class="search">
    Search author or text
    <input
      type="search"
      placeholder="e.g. Einstein"
      [value]="searchTerm()"
      (input)="onSearch($event)"
    />
  </label>

  @switch (status()) {
    @case ('loading') {
      <p class="message" role="status">Loading quotes…</p>
    }
    @case ('error') {
      <div class="message error" role="alert">
        <p>{{ errorMessage() }}</p>
        <button type="button" (click)="retry()">Try again</button>
      </div>
    }
    @case ('success') {
      @if (quotes().length === 0) {
        <p class="message">No quotes yet.</p>
      } @else if (visibleCount() === 0) {
        <p class="message">No quotes match your search "{{ searchTerm() }}" on this page.</p>
      } @else {
        <p class="count">Showing {{ visibleCount() }} of {{ quotes().length }} quotes on this page</p>

        <ul class="quotes">
          @for (quote of filteredQuotes(); track quote.id) {
            <li class="quote">
              <blockquote>{{ quote.text }}</blockquote>
              <p class="author">— {{ quote.author }}</p>
              <p class="meta">
                Added {{ quote.createdAt | date: 'd MMM y, HH:mm' }} ·
                Saved in {{ quote.savedInCollections }}
                {{ quote.savedInCollections === 1 ? 'collection' : 'collections' }}
              </p>
            </li>
          }
        </ul>
      }
    }
  }

  <nav class="paging" aria-label="Quote pages">
    <button type="button" (click)="previousPage()" [disabled]="isFirstPage() || status() === 'loading'">
      Previous
    </button>
    @if (hasLoaded()) {
      <span>Page {{ page() }} of {{ totalPages() }} ({{ totalCount() }} quotes)</span>
    }
    <button type="button" (click)="nextPage()" [disabled]="isLastPage() || status() === 'loading'">
      Next
    </button>
  </nav>
</section>
```

/quotes-web/src/app/quotes/quote.service.ts :

```ts
import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { API_BASE_URL } from '../api.config';
import { PagedResult, QuoteListItem } from './quote.models';

/** Talks to the quote endpoints of QuotesAPI. The component never calls HttpClient itself. */
@Injectable({ providedIn: 'root' })
export class QuoteService {
  // inject() instead of constructor parameters.
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(API_BASE_URL);

  /**
   * GET /api/quotes?page=&size=
   * The API accepts page >= 1 and size 1..100; anything else returns 400 (ProblemDetails).
   */
  getQuotes(page: number, size: number): Observable<PagedResult<QuoteListItem>> {
    const params = new HttpParams().set('page', page).set('size', size);

    return this.http
      .get<PagedResult<QuoteListItem>>(`${this.baseUrl}/api/quotes`, { params })
      .pipe(
        map((result) => ({
          ...result,
          items: result.items.map((quote) => ({ ...quote, createdAt: asUtc(quote.createdAt) })),
        })),
      );
  }
}

/**
 * The API sets CreatedAt with DateTime.UtcNow, but SQL Server's datetime2 column does not keep
 * the "UTC" kind, so the JSON value comes back without a "Z" (e.g. "2026-12-14T05:33:22.123").
 * The browser would read such a string as LOCAL time (5h30 off in India).
 * Adding "Z" when there is no time zone in the string makes the browser read it as UTC.
 */
function asUtc(value: string): string {
  const hasTimeZone = /(Z|[+-]\d{2}:\d{2})$/i.test(value);
  return hasTimeZone ? value : `${value}Z`;
}
```

/quotes-web/src/app/quotes/quote.models.ts :

```ts
/**
 * Shapes of the JSON returned by GET /api/quotes.
 * They mirror the C# records in quotes-api (ASP.NET Core sends property names in camelCase):
 * - QuoteListItem -> Features/Quotes/Queries/QuoteReadModels.cs
 * - PagedResult   -> Contracts/PagedResult.cs
 * These are TypeScript types only: they are NOT checked at runtime. If the API renames a
 * field, the code still compiles and the value is simply undefined in the browser.
 */
export interface QuoteListItem {
  id: number;
  author: string;
  text: string;
  /** ISO 8601 date-time string, the moment the quote was created (UTC on the server). */
  createdAt: string;
  /** How many collections contain this quote. */
  savedInCollections: number;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  size: number;
  totalCount: number;
}
```

/quotes-web/src/app/api.config.ts :

```ts
import { InjectionToken } from '@angular/core';

/**
 * Base URL of the QuotesAPI backend (Week-1 project in ../quotes-api).
 * The value is set in ONE place: the providers in app.config.ts.
 * Services read it with inject(API_BASE_URL), so no component hardcodes the URL.
 */
export const API_BASE_URL = new InjectionToken<string>('API_BASE_URL');
```

/quotes-web/src/app/app.config.ts :

```ts
import {
  ApplicationConfig,
  provideBrowserGlobalErrorListeners,
  provideZonelessChangeDetection,
} from '@angular/core';
import { provideHttpClient, withFetch } from '@angular/common/http';
import { API_BASE_URL } from './api.config';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // Zoneless is already the default in Angular 21; it is written here on purpose so a
    // reviewer can see it. There is no zone.js: Angular re-renders only when a signal read
    // in a template changes, a template event fires, or markForCheck() is called.
    provideZonelessChangeDetection(),
    provideHttpClient(withFetch()),
    // `dotnet run` in quotes-api/QuotesApi listens here (no launchSettings.json, so the .NET default).
    { provide: API_BASE_URL, useValue: 'http://localhost:5000' },
  ],
};
```

/quotes-web/src/app/app.ts :

```ts
import { Component } from '@angular/core';
import { QuoteListComponent } from './quotes/quote-list.component';

@Component({
  selector: 'app-root',
  imports: [QuoteListComponent],
  template: '<app-quote-list />',
})
export class App {}
```

