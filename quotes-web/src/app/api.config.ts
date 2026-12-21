import { InjectionToken } from '@angular/core';

/**
 * Base URL of the QuotesAPI backend (Week-1 project in ../quotes-api).
 * The value is set in ONE place: the providers in app.config.ts.
 * Services read it with inject(API_BASE_URL), so no component hardcodes the URL.
 */
export const API_BASE_URL = new InjectionToken<string>('API_BASE_URL');
