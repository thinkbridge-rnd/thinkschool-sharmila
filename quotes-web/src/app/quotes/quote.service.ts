import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { API_BASE_URL } from '../api.config';
import {
  CreateQuoteRequest,
  PagedResult,
  QuoteDetails,
  QuoteListItem,
  QuoteResponse,
} from './quote.models';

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

  /**
   * POST /api/quotes. Needs a token, which authInterceptor adds.
   * 400 = a field broke a rule, 401 = no or expired token, 403 = no quotes.write scope.
   */
  createQuote(request: CreateQuoteRequest): Observable<QuoteResponse> {
    return this.http.post<QuoteResponse>(`${this.baseUrl}/api/quotes`, request);
  }

  /**
   * DELETE /api/quotes/{id}. Needs a token, which authInterceptor adds. 204 = deleted.
   * 401 = no or expired token, 403 = someone else's quote, 404 = unknown or already deleted.
   */
  deleteQuote(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/api/quotes/${id}`);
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
