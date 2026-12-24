import { Component, computed, inject, input, numberAttribute, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { Observable, Subject, catchError, map, merge, of, switchMap, tap } from 'rxjs';
import { AppError } from '../shared/http/app-error';
import { QuoteService } from './quote.service';
import { QuoteDetails } from './quote.models';

/** What one detail request ends with: the quote, or an error message. */
type DetailResult =
  { kind: 'quote'; quote: QuoteDetails } | { kind: 'error'; message: string; canRetry: boolean };

/**
 * The page /quotes/:id. Shows one quote from GET /api/quotes/{id}.
 * The id comes from the URL, so a refresh or a shared link opens the same quote.
 */
@Component({
  selector: 'app-quote-detail',
  imports: [DatePipe, RouterLink],
  templateUrl: './quote-detail.component.html',
  styleUrl: './quote-detail.component.css',
})
export class QuoteDetailComponent {
  private readonly quoteService = inject(QuoteService);

  /**
   * The route param `:id`, set by the router (withComponentInputBinding). The URL always holds
   * text, so it is changed to a number here. NaN when it is not a number, e.g. /quotes/abc.
   */
  readonly id = input.required({ transform: numberAttribute });

  // ---------- state: one signal each for loading, error and data ----------
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly quote = signal<QuoteDetails | null>(null);

  /** False for a quote that does not exist: the same request would give the same answer. */
  readonly canRetry = signal(false);

  readonly collectionCount = computed(() => this.quote()?.collections.length ?? 0);

  /**
   * "Try again" clicks. Needed because setting a signal to the SAME value notifies nobody:
   * after an error, opening the same URL again would not send a new request.
   */
  private readonly retries = new Subject<void>();

  constructor() {
    // RACE PROTECTION: when only `:id` changes (e.g. browser Back from quote B to quote A), the
    // router keeps this component and sets a new id, maybe before the old answer has arrived.
    // switchMap UNSUBSCRIBES from the previous request when a new id comes in, so HttpClient
    // cancels it and a late answer can never overwrite the newer quote on the screen.
    // (A plain subscribe() per id would let whichever answer arrives LAST win.)
    merge(
      toObservable(this.id),
      this.retries.pipe(map(() => this.id())), // retry = load the current id again
    )
      .pipe(
        tap(() => {
          // Clear the old quote at once, so the previous quote is never shown under the new id.
          this.quote.set(null);
          this.error.set(null);
          this.loading.set(true);
        }),
        switchMap((id) => this.load(id)),
        takeUntilDestroyed(),
      )
      .subscribe((result) => {
        this.loading.set(false);
        if (result.kind === 'quote') {
          this.quote.set(result.quote);
        } else {
          this.error.set(result.message);
          this.canRetry.set(result.canRetry);
        }
      });
  }

  retry(): void {
    this.retries.next();
  }

  private load(id: number): Observable<DetailResult> {
    if (!Number.isInteger(id)) {
      // The user typed something like /quotes/abc. The API has no such URL, so do not call it.
      return of({ kind: 'error', message: 'This is not a valid quote link.', canRetry: false });
    }

    return this.quoteService.getQuote(id).pipe(
      map((quote): DetailResult => ({ kind: 'quote', quote })),
      // catchError INSIDE switchMap: one failed request (e.g. a 404) must not end the whole
      // stream, otherwise Try again or another id would do nothing.
      catchError((error: AppError) =>
        of<DetailResult>({
          kind: 'error',
          message: describeDetailError(error, id),
          canRetry: error.status !== 404,
        }),
      ),
    );
  }
}

function describeDetailError(error: AppError, id: number): string {
  if (error.status === 0) {
    return 'Cannot reach the Quotes API. Is it running?';
  }
  if (error.status === 404) {
    // The API answers 404 "Quote not found" for an unknown or soft-deleted id.
    return `Quote #${id} was not found. It may have been deleted.`;
  }
  return error.message;
}
