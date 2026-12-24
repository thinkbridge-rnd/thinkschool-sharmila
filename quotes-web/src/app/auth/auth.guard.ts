import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

/**
 * Lets a signed-in user through. Anyone else goes to /sign-in, and `returnUrl` remembers the
 * page they asked for. It returns a UrlTree instead of calling navigate(), so the router
 * cancels the first navigation and redirects in one step.
 *
 * This is for the user's convenience, not for security: code in the browser can be changed.
 * The real protection is the API, which answers 401 without a valid token.
 */
export const authGuard: CanActivateFn = (_route, state) => {
  const router = inject(Router);

  return (
    inject(AuthService).isSignedIn() ||
    router.createUrlTree(['/sign-in'], { queryParams: { returnUrl: state.url } })
  );
};
