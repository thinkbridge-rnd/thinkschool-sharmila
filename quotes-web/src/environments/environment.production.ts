/**
 * Used by `ng build` instead of environment.ts (see fileReplacements in angular.json).
 *
 * This is the address of QuotesProxy, not of QuotesAPI. The API only answers callers with a
 * Managed Identity token, and a browser cannot have one, so the proxy makes the call.
 * Everything in this file can be read by anyone who opens the website: never put a secret here.
 */
export const environment = {
  apiBaseUrl:
    'https://ca-proxy-cbqpdjthkb5ga.ambitioussea-756ec566.centralindia.azurecontainerapps.io',
};
