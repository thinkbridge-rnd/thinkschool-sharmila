# Agent output – Piece 2 (component + service)

This is the code the agent wrote, copied exactly as it is in my repo.

- `quote-detail.component.ts / .html` – the detail component (signals: loading, error, quote)
- `quote.service.ts` – the service (`GET /api/quotes` and `GET /api/quotes/{id}`)


/quotes-web/src/app/quotes/quote-detail.component.ts :

```ts
import { Component, computed, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Observable, Subject, catchError, map, merge, of, switchMap, tap } from 'rxjs';
import { QuoteService } from './quote.service';
import { QuoteDetails } from './quote.models';

/** What one detail request ends with: the quote, or an error message. */
type DetailResult = { kind: 'quote'; quote: QuoteDetails } | { kind: 'error'; message: string };

/**
 * Shows one quote from GET /api/quotes/{id}.
 * The parent passes the selected id; null means "nothing selected".
 */
@Component({
  selector: 'app-quote-detail',
  imports: [DatePipe],
  templateUrl: './quote-detail.component.html',
  styleUrl: './quote-detail.component.css',
})
export class QuoteDetailComponent {
  private readonly quoteService = inject(QuoteService);

  /** Signal input: the id of the quote to show, set by QuoteListComponent. */
  readonly quoteId = input<number | null>(null);

  /** Tells the parent the user closed the panel. */
  readonly closed = output<void>();

  // ---------- state: one signal each for loading, error and data ----------
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly quote = signal<QuoteDetails | null>(null);

  readonly collectionCount = computed(() => this.quote()?.collections.length ?? 0);

  /**
   * "Try again" clicks. Needed because setting a signal to the SAME value notifies nobody:
   * after an error, selecting the same quote again would not send a new request.
   */
  private readonly retries = new Subject<void>();

  constructor() {
    // RACE PROTECTION: the user can click quote A and then quote B before A's answer arrives.
    // switchMap UNSUBSCRIBES from the previous request when a new id comes in, so HttpClient
    // cancels it and A's late answer can never overwrite B on the screen.
    // (A plain subscribe() per click would let whichever answer arrives LAST win.)
    merge(
      toObservable(this.quoteId),
      this.retries.pipe(map(() => this.quoteId())), // retry = load the current id again
    )
      .pipe(
        tap((id) => {
          // Clear the old quote at once, so the previous quote is never shown under the new id.
          this.quote.set(null);
          this.error.set(null);
          this.loading.set(id !== null);
        }),
        switchMap((id) => (id === null ? of(null) : this.load(id))),
        takeUntilDestroyed(),
      )
      .subscribe((result) => {
        this.loading.set(false);
        if (result?.kind === 'quote') {
          this.quote.set(result.quote);
        } else if (result?.kind === 'error') {
          this.error.set(result.message);
        }
      });
  }

  retry(): void {
    this.retries.next();
  }

  private load(id: number): Observable<DetailResult> {
    return this.quoteService.getQuote(id).pipe(
      map((quote): DetailResult => ({ kind: 'quote', quote })),
      // catchError INSIDE switchMap: one failed request (e.g. a 404) must not end the whole
      // stream, otherwise clicking another quote afterwards would do nothing.
      catchError((error: HttpErrorResponse) =>
        of<DetailResult>({ kind: 'error', message: describeDetailError(error, id) }),
      ),
    );
  }
}

function describeDetailError(error: HttpErrorResponse, id: number): string {
  if (error.status === 0) {
    return 'Cannot reach the Quotes API. Is it running?';
  }
  if (error.status === 404) {
    // The API answers 404 "Quote not found" for an unknown or soft-deleted id.
    return `Quote #${id} was not found. It may have been deleted.`;
  }
  return `The API returned an error (${error.status}). Please try again.`;
}
```

/quotes-web/src/app/quotes/quote-detail.component.html :

```html
<aside class="quote-detail" aria-label="Quote details">
  @if (quoteId() === null) {
    <p class="hint">Select a quote to see its details.</p>
  } @else if (loading()) {
    <p class="message" role="status">Loading quote #{{ quoteId() }}…</p>
  } @else if (error(); as message) {
    <div class="message error" role="alert">
      <p>{{ message }}</p>
      <button type="button" (click)="retry()">Try again</button>
    </div>
  } @else if (quote(); as q) {
    <h2>Quote #{{ q.id }}</h2>
    <blockquote>{{ q.text }}</blockquote>
    <p class="author">— {{ q.author }}</p>
    <p class="meta">Added {{ q.createdAt | date: 'd MMM y, HH:mm' }}</p>

    <h3>Collections ({{ collectionCount() }})</h3>
    @if (collectionCount() === 0) {
      <p class="hint">Not in any collection yet.</p>
    } @else {
      <ul class="collections">
        @for (name of q.collections; track name) {
          <li>{{ name }}</li>
        }
      </ul>
    }
  }

  @if (quoteId() !== null) {
    <button type="button" class="close" (click)="closed.emit()">Close</button>
  }
</aside>
```

/quotes-web/src/app/quotes/quote.service.ts :

```ts
import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { API_BASE_URL } from '../api.config';
import { PagedResult, QuoteDetails, QuoteListItem } from './quote.models';

/** Talks to the quote endpoints of QuotesAPI. The components never call HttpClient themselves. */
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

  /**
   * GET /api/quotes/{id}
   * Returns 404 (ProblemDetails "Quote not found") when the id does not exist or was soft-deleted.
   */
  getQuote(id: number): Observable<QuoteDetails> {
    return this.http
      .get<QuoteDetails>(`${this.baseUrl}/api/quotes/${id}`)
      .pipe(map((quote) => ({ ...quote, createdAt: asUtc(quote.createdAt) })));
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

