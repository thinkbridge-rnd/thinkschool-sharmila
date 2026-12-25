import {
  Component,
  DestroyRef,
  ElementRef,
  Injector,
  afterNextRender,
  inject,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { AuthService } from './auth.service';
import {
  applyServerErrors,
  clearServerErrors,
  fieldError,
  trimmedText,
} from '../shared/form-errors';
import { AppError } from '../shared/http/app-error';

/**
 * Small sign-in form. It exists because POST /api/quotes needs a token.
 * Used by the sign-in view, and by the create form when the token expires while writing.
 */
@Component({
  selector: 'app-sign-in',
  imports: [ReactiveFormsModule],
  templateUrl: './sign-in.component.html',
  styleUrl: '../shared/form.css',
})
export class SignInComponent {
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);

  /** The token is stored; the parent decides what happens next. */
  readonly signedIn = output<void>();

  // Same rules as LoginRequestValidator in the API: the email is trimmed, the password is not.
  readonly form = new FormGroup({
    email: new FormControl('', { nonNullable: true, validators: trimmedText() }),
    password: new FormControl('', { nonNullable: true, validators: Validators.required }),
  });

  readonly submitting = signal(false);
  readonly generalError = signal<string | null>(null);

  private readonly emailInput = viewChild<ElementRef<HTMLElement>>('emailInput');
  private readonly passwordInput = viewChild<ElementRef<HTMLElement>>('passwordInput');

  constructor() {
    // Opening the form puts the cursor in the first field.
    afterNextRender(() => this.emailInput()?.nativeElement.focus());
  }

  emailError(): string | null {
    return fieldError(this.form.controls.email, 'Email');
  }

  passwordError(): string | null {
    return fieldError(this.form.controls.password, 'Password');
  }

  submit(): void {
    if (this.submitting()) {
      return;
    }

    this.generalError.set(null);
    clearServerErrors(this.form);
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      this.focusFirstError();
      return;
    }

    const { email, password } = this.form.getRawValue();
    this.submitting.set(true);

    this.auth
      .login({ email: email.trim(), password })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.submitting.set(false);
          this.form.reset(); // do not keep the password in the page
          this.signedIn.emit();
        },
        error: (error: AppError) => {
          this.submitting.set(false);
          if (applyServerErrors(this.form, error)) {
            this.focusFirstError();
          } else {
            this.generalError.set(describeSignInError(error));
          }
        },
      });
  }

  private focusFirstError(): void {
    // After the render, so aria-invalid and the error text are already there when the field
    // gets the focus and the screen reader reads it.
    afterNextRender(
      () => {
        const first = this.form.controls.email.invalid ? this.emailInput() : this.passwordInput();
        first?.nativeElement.focus();
      },
      { injector: this.injector },
    );
  }
}

function describeSignInError(error: AppError): string {
  if (error.status === 0) {
    return 'Cannot reach the Quotes API. Is it running?';
  }
  if (error.status === 401) {
    return 'Wrong email or password.';
  }
  if (error.status === 429) {
    return 'Too many attempts. Please wait one minute and try again.';
  }
  return `Sign-in failed (${error.status}). Please try again.`;
}
