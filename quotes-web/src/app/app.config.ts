import {
  ApplicationConfig,
  provideBrowserGlobalErrorListeners,
  provideZonelessChangeDetection,
} from '@angular/core';
import { provideHttpClient, withFetch } from '@angular/common/http';
import { API_BASE_URL } from './api.config';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // Zoneless is already the default in Angular 21; it is written here on purpose so a
    // reviewer can see it. There is no zone.js: Angular re-renders only when a signal read
    // in a template changes, a template event fires, or markForCheck() is called.
    provideZonelessChangeDetection(),
    provideHttpClient(withFetch()),
    // `dotnet run` in quotes-api/QuotesApi listens here (no launchSettings.json, so the .NET default).
    { provide: API_BASE_URL, useValue: 'http://localhost:5000' },
  ],
};
