import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { QuotesStateService } from '../quotes/quotes-state.service';

@Component({
  selector: 'app-home',
  imports: [RouterLink],
  templateUrl: './home.component.html',
  styleUrl: './home.component.css',
})
export class HomeComponent {
  private readonly quotesState = inject(QuotesStateService);

  /** Like "Show quotes" in the menu: open a fresh list, not the one with an old search. */
  clearSearch(): void {
    this.quotesState.setSearchTerm('');
  }
}
