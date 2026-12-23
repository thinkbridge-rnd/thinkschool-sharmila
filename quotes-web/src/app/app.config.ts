import {
  ApplicationConfig,
  provideBrowserGlobalErrorListeners,
  provideZonelessChangeDetection,
} from '@angular/core';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { API_BASE_URL } from './api.config';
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
    // The ORDER matters: a request goes through this list from left to right, the answer comes
    // back from right to left. So retry sees a failure first, and errorInterceptor only turns
    // the final failure into an AppError.
    provideHttpClient(
      withFetch(),
      withInterceptors([errorInterceptor, authInterceptor, retryInterceptor]),
    ),
    // `dotnet run` in quotes-api/QuotesApi listens here (no launchSettings.json, so the .NET default).
    { provide: API_BASE_URL, useValue: 'http://localhost:5000' },
  ],
};
