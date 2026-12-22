import { Component, inject, signal } from '@angular/core';
import { AuthService } from './auth/auth.service';
import { SignInComponent } from './auth/sign-in.component';
import { QuoteCreateComponent } from './quotes/quote-create.component';
import { QuoteCreateSignalComponent } from './quotes/quote-create-signal.component';
import { QuoteListComponent } from './quotes/quote-list.component';

type View = 'home' | 'quotes' | 'create' | 'create-signal' | 'sign-in';

/** The menu on top and one view below it. The `view` signal decides which one is shown. */
@Component({
  selector: 'app-root',
  imports: [SignInComponent, QuoteCreateComponent, QuoteCreateSignalComponent, QuoteListComponent],
  templateUrl: './app.html',
  styleUrl: './app.css',
})
export class App {
  private readonly auth = inject(AuthService);

  readonly isSignedIn = this.auth.isSignedIn;
  readonly view = signal<View>('home');

  /** The create form to open after signing in: the one the user asked for. */
  createView: View = 'create';

  show(view: View): void {
    // Creating a quote needs a token, so sign-in comes first. This is only for the user's
    // convenience: the real protection is the API, which answers 401 without a token.
    if ((view === 'create' || view === 'create-signal') && !this.isSignedIn()) {
      this.createView = view;
      view = 'sign-in';
    }
    this.view.set(view);
  }

  signOut(): void {
    this.auth.clearToken();
    this.view.set('home');
  }
}
