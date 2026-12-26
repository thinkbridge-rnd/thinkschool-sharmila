import {
  ApplicationConfig,
  provideBrowserGlobalErrorListeners,
  provideZonelessChangeDetection,
} from '@angular/core';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import {
  provideRouter,
  withComponentInputBinding,
  withInMemoryScrolling,
  withViewTransitions,
} from '@angular/router';
import { API_BASE_URL } from './api.config';
import { routes } from './app.routes';
import { environment } from '../environments/environment';
import { authInterceptor } from './shared/http/auth.interceptor';
import { errorInterceptor } from './shared/http/error.interceptor';
import { retryInterceptor } from './shared/http/retry.interceptor';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // Zoneless is already the default in Angular 21; it is written here on purpose so a
    // reviewer can see it. There is no zone.js: Angular re-renders only when a signal read
    // in a template changes, a template event fires, or markForCheck() is called.
    provideZonelessChangeDetection(),
    provideRouter(
      routes,
      // Route and query params arrive as inputs: `:id` -> QuoteDetailComponent.id,
      // `?page=` -> QuoteListComponent.page.
      withComponentInputBinding(),
      // A new page starts at the top, not at the scroll position of the previous page.
      withInMemoryScrolling({ scrollPositionRestoration: 'enabled' }),
      // Animates between two pages. A browser without the View Transitions API just switches.
      withViewTransitions({ skipInitialTransition: true }),
    ),
    // The ORDER matters: a request goes through this list from left to right, the answer comes
    // back from right to left. So retry sees a failure first, and errorInterceptor only turns
    // the final failure into an AppError.
    provideHttpClient(
      withFetch(),
      withInterceptors([errorInterceptor, authInterceptor, retryInterceptor]),
    ),
    // The local API while developing, the proxy in Azure on the live website.
    { provide: API_BASE_URL, useValue: environment.apiBaseUrl },
  ],
};
