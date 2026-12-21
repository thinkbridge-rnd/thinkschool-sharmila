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
