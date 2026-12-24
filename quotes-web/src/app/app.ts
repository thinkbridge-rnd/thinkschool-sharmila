import { Component, inject } from '@angular/core';
import {
  IsActiveMatchOptions,
  Router,
  RouterLink,
  RouterLinkActive,
  RouterOutlet,
} from '@angular/router';
import { AuthService } from './auth/auth.service';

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

  readonly isSignedIn = this.auth.isSignedIn;

  /** Marks "Show quotes" on /quotes and /quotes?page=2, but not on /quotes/5 or /quotes/new. */
  readonly samePath: IsActiveMatchOptions = {
    paths: 'exact',
    queryParams: 'ignored',
    matrixParams: 'ignored',
    fragment: 'ignored',
  };

  signOut(): void {
    this.auth.clearToken();
    void this.router.navigateByUrl('/');
  }
}
