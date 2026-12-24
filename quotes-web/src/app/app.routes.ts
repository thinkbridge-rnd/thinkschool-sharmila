import { Routes } from '@angular/router';
import { authGuard } from './auth/auth.guard';

/**
 * Every page is lazy: `loadComponent` with a dynamic import() puts it in its own JS file,
 * which the browser downloads only when that page is opened for the first time.
 *
 * Reading quotes is open to everyone, as in the API. Only the create pages have the guard,
 * because POST /api/quotes is the call that needs a token.
 */
export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    title: 'Quotes - Home',
    loadComponent: () => import('./home/home.component').then((m) => m.HomeComponent),
  },
  {
    path: 'quotes',
    title: 'Quotes - All quotes',
    loadComponent: () => import('./quotes/quote-list.component').then((m) => m.QuoteListComponent),
  },
  // The ORDER matters: the first match wins, so `quotes/new` must stay above `quotes/:id`.
  // Otherwise "new" would be read as a quote id.
  {
    path: 'quotes/new',
    title: 'Quotes - Create a quote',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./quotes/quote-create.component').then((m) => m.QuoteCreateComponent),
  },
  {
    path: 'quotes/new-signal',
    title: 'Quotes - Create a quote (Signal Forms)',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./quotes/quote-create-signal.component').then((m) => m.QuoteCreateSignalComponent),
  },
  {
    // `:id` is the `id` field of GET /api/quotes, and goes into GET /api/quotes/{id}.
    path: 'quotes/:id',
    title: 'Quotes - Quote details',
    loadComponent: () =>
      import('./quotes/quote-detail.component').then((m) => m.QuoteDetailComponent),
  },
  {
    path: 'sign-in',
    title: 'Quotes - Sign in',
    loadComponent: () => import('./auth/sign-in-page.component').then((m) => m.SignInPageComponent),
  },
  { path: '**', redirectTo: '' },
];
