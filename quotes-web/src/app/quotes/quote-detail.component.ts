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
