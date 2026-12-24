import { Component, inject } from '@angular/core';
import {
  IsActiveMatchOptions,
  Router,
  RouterLink,
  RouterLinkActive,
  RouterOutlet,
} from '@angular/router';
import { AuthService } from './auth/auth.service';
import { QuotesStateService } from './quotes/quotes-state.service';

/** The menu on top. The router shows the page that belongs to the URL below it. */
@Component({
  selector: 'app-root',
  imports: [RouterLink, RouterLinkActive, RouterOutlet],
  templateUrl: './app.html',
  styleUrl: './app.css',
})
export class App {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly quotesState = inject(QuotesStateService);

  readonly isSignedIn = this.auth.isSignedIn;

  /** Marks "Show quotes" on /quotes and /quotes?page=2, but not on /quotes/5 or /quotes/new. */
  readonly samePath: IsActiveMatchOptions = {
    paths: 'exact',
    queryParams: 'ignored',
    matrixParams: 'ignored',
    fragment: 'ignored',
  };

  /** The menu opens a fresh list. "Back to quotes" does not call this, so it keeps the search. */
  clearSearch(): void {
    this.quotesState.setSearchTerm('');
  }

  signOut(): void {
    this.auth.clearToken();
    void this.router.navigateByUrl('/');
  }
}
