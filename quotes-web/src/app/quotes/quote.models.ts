/**
 * Shapes of the JSON returned by GET /api/quotes and GET /api/quotes/{id}.
 * They mirror the C# records in quotes-api (ASP.NET Core sends property names in camelCase):
 * - QuoteListItem, QuoteDetails -> Features/Quotes/Queries/QuoteReadModels.cs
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

/**
 * One quote on its own (GET /api/quotes/{id}).
 * Mirrors QuoteDetails in Features/Quotes/Queries/QuoteReadModels.cs.
 * Note: it has `collections` (names), NOT `savedInCollections` (a count) like the list item.
 */
export interface QuoteDetails {
  id: number;
  author: string;
  text: string;
  /** ISO 8601 date-time string (UTC on the server). */
  createdAt: string;
  /** Names of the collections that contain this quote, A to Z. Empty when it is in none. */
  collections: string[];
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  size: number;
  totalCount: number;
}

/** Limits of Quote.Create in the API (Quote.MaxAuthorLength, Quote.MaxTextLength), after trimming. */
export const MAX_AUTHOR_LENGTH = 200;
export const MAX_TEXT_LENGTH = 1000;

/** Body of POST /api/quotes. Mirrors Contracts/CreateQuoteRequest.cs. */
export interface CreateQuoteRequest {
  author: string;
  text: string;
}

/** What POST /api/quotes returns with 201. Mirrors Contracts/QuoteResponse.cs (no createdAt). */
export interface QuoteResponse {
  id: number;
  author: string;
  text: string;
}
