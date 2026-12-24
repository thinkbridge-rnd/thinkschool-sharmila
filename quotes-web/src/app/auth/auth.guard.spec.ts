import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree } from '@angular/router';
import { AuthService } from './auth.service';
import { authGuard } from './auth.guard';

describe('authGuard', () => {
  function runGuard(isSignedIn: boolean, url: string) {
    TestBed.configureTestingModule({
      providers: [{ provide: AuthService, useValue: { isSignedIn: () => isSignedIn } }],
    });
    return TestBed.runInInjectionContext(() =>
      authGuard({} as ActivatedRouteSnapshot, { url } as RouterStateSnapshot),
    );
  }

  it('lets a signed-in user through', () => {
    expect(runGuard(true, '/quotes/new')).toBe(true);
  });

  it('redirects to /sign-in and remembers the page the user asked for', () => {
    const result = runGuard(false, '/quotes/new-signal');
    expect(result).toBeInstanceOf(UrlTree);
    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe(
      '/sign-in?returnUrl=%2Fquotes%2Fnew-signal',
    );
  });
});
