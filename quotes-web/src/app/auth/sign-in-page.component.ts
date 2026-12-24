import { Component, inject, input } from '@angular/core';
import { Router } from '@angular/router';
import { SignInComponent } from './sign-in.component';

/** The /sign-in page. The form itself is SignInComponent, which the create forms use too. */
@Component({
  selector: 'app-sign-in-page',
  imports: [SignInComponent],
  template: `
    <h1>Sign in</h1>
    <app-sign-in (signedIn)="continue()" />
  `,
})
export class SignInPageComponent {
  private readonly router = inject(Router);

  /** From ?returnUrl=, set by authGuard. Missing when the user clicked "Sign in" in the menu. */
  readonly returnUrl = input<string>();

  continue(): void {
    // navigateByUrl only moves inside this app, so a returnUrl cannot send the user to another
    // website. replaceUrl: the Back button must not return to the sign-in form.
    void this.router.navigateByUrl(this.returnUrl() || '/quotes/new', { replaceUrl: true });
  }
}
