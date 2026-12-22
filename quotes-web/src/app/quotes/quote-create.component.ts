import {
  Component,
  DestroyRef,
  ElementRef,
  Injector,
  afterNextRender,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { HttpErrorResponse } from '@angular/common/http';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { AuthService } from '../auth/auth.service';
import { SignInComponent } from '../auth/sign-in.component';
import {
  applyServerErrors,
  clearServerErrors,
  fieldError,
  trimmedText,
} from '../shared/form-errors';
import { MAX_AUTHOR_LENGTH, MAX_TEXT_LENGTH } from './quote.models';
import { QuoteService } from './quote.service';

/** The "Create a quote" form: POST /api/quotes with exactly two fields, author and text. */
@Component({
  selector: 'app-quote-create',
  imports: [ReactiveFormsModule, SignInComponent],
  templateUrl: './quote-create.component.html',
  styleUrl: '../shared/form.css',
})
export class QuoteCreateComponent {
  private readonly quoteService = inject(QuoteService);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);

  readonly form = new FormGroup({
    author: new FormControl('', {
      nonNullable: true,
      validators: trimmedText(MAX_AUTHOR_LENGTH),
    }),
    text: new FormControl('', {
      nonNullable: true,
      validators: trimmedText(MAX_TEXT_LENGTH),
    }),
  });

  readonly submitting = signal(false);
  /** Problems that belong to no single field: 401, 403, 500, API not reachable. */
  readonly generalError = signal<string | null>(null);
  /** True after a 401: shows the sign-in form above this one. */
  readonly signInExpired = signal(false);
  /** Id of the quote that was just saved; null = nothing to report. */
  readonly savedId = signal<number | null>(null);

  private readonly authorInput = viewChild.required<ElementRef<HTMLElement>>('authorInput');
  private readonly textInput = viewChild.required<ElementRef<HTMLElement>>('textInput');

  constructor() {
    // Opening the form puts the cursor in the first field.
    afterNextRender(() => this.authorInput().nativeElement.focus());
  }

  continueAfterSignIn(): void {
    this.signInExpired.set(false);
    this.generalError.set(null);
    this.authorInput().nativeElement.focus();
  }

  authorError(): string | null {
    return fieldError(this.form.controls.author, 'Author');
  }

  textError(): string | null {
    return fieldError(this.form.controls.text, 'Quote text');
  }

  statusMessage(): string {
    if (this.submitting()) {
      return 'Saving…';
    }
    return this.savedId() === null ? '' : `Quote #${this.savedId()} was saved.`;
  }

  submit(): void {
    // The button is only aria-disabled while saving (a disabled button would lose the keyboard
    // focus), and Enter in the author field submits too. So the double submit is blocked here.
    if (this.submitting()) {
      return;
    }

    this.generalError.set(null);
    this.savedId.set(null);
    clearServerErrors(this.form);
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      this.focusFirstError();
      return;
    }

    if (!this.auth.isSignedIn()) {
      this.generalError.set('Please sign in first, then submit again. Your text is kept.');
      return;
    }

    const { author, text } = this.form.getRawValue();
    this.submitting.set(true);

    this.quoteService
      .createQuote({ author: author.trim(), text: text.trim() })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (created) => {
          this.form.reset(); // also marks the fields untouched, so no "required" errors appear
          this.savedId.set(created.id);
          this.submitting.set(false);
        },
        error: (error: HttpErrorResponse) => {
          this.submitting.set(false);
          this.handleError(error);
        },
      });
  }

  private handleError(error: HttpErrorResponse): void {
    if (applyServerErrors(this.form, error)) {
      this.focusFirstError();
      return;
    }
    if (error.status === 401) {
      this.auth.clearToken();
      this.signInExpired.set(true);
    }
    this.generalError.set(describeCreateError(error));
  }

  private focusFirstError(): void {
    // After the render, so aria-invalid and the error text are already there when the field
    // gets the focus and the screen reader reads it.
    afterNextRender(
      () => {
        const first = this.form.controls.author.invalid ? this.authorInput() : this.textInput();
        first.nativeElement.focus();
      },
      { injector: this.injector },
    );
  }
}

export function describeCreateError(error: HttpErrorResponse): string {
  switch (error.status) {
    case 0:
      return 'Cannot reach the Quotes API. Is it running? Your text is kept.';
    case 401:
      return 'Your sign-in has expired. Sign in again, then submit again. Your text is kept.';
    case 403:
      return 'Your account is not allowed to create quotes.';
    default:
      return `The quote was not saved (error ${error.status}). Please try again. Your text is kept.`;
  }
}
