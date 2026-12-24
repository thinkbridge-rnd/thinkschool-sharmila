import { Component, computed, effect, inject, input } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { DatePipe } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { QuotesStateService } from './quotes-state.service';

/**
 * The page /quotes: a list of quotes with a search box and paging.
 * Each quote is a link to /quotes/:id (QuoteDetailComponent).
 *
 * This component only shows things and passes on what the user does. The data, the loading and
 * the search live in QuotesStateService.
 */
@Component({
  selector: 'app-quote-list',
  imports: [DatePipe, RouterLink],
  templateUrl: './quote-list.component.html',
  styleUrl: './quote-list.component.css',
})
export class QuoteListComponent {
  private readonly router = inject(Router);
  readonly state = inject(QuotesStateService);

  /**
   * The page number from the URL (/quotes?page=3), set by the router. The URL owns it, so a
   * refresh, a shared link and browser Back all open the same page.
   */
  readonly page = input(1, { transform: toPageNumber });

  readonly isFirstPage = computed(() => this.page() <= 1);
  readonly isLastPage = computed(() => this.page() >= this.state.totalPages());

  constructor() {
    // effect() is for SIDE EFFECTS: doing something outside the signal world (here: writing to
    // the console) when a signal changes. computed() must stay pure and return a value, so it is
    // the wrong tool for logging. The effect runs once at start, then every time searchTerm changes.
    effect(() => {
      console.log(`[QuoteList] searchTerm changed to "${this.state.searchTerm()}"`);
    });

    // Loads the page when the list opens, and again every time ?page= changes.
    toObservable(this.page)
      .pipe(takeUntilDestroyed())
      .subscribe((page) => this.state.load(page));
  }

  onSearch(event: Event): void {
    this.state.setSearchTerm((event.target as HTMLInputElement).value);
  }

  previousPage(): void {
    if (!this.isFirstPage()) {
      // min(): from ?page=999 go to the last real page, not to 998.
      this.goToPage(Math.min(this.page() - 1, this.state.totalPages()));
    }
  }

  nextPage(): void {
    if (!this.isLastPage()) {
      this.goToPage(this.page() + 1);
    }
  }

  retry(): void {
    this.state.load(this.page());
  }

  /** Only changes the URL; the new `page` input then loads the quotes. */
  private goToPage(page: number): void {
    void this.router.navigate(['/quotes'], { queryParams: { page } });
  }
}

/** ?page= can be missing or anything the user typed; everything invalid means page 1. */
function toPageNumber(value: unknown): number {
  const page = Number(value);
  return Number.isInteger(page) && page >= 1 ? page : 1;
}
