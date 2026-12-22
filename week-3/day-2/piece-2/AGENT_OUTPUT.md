# Agent output - Create quote form with Signal Forms

This is the code the agent wrote, copied as it is in my repo: the form component and its template.

The form calls `createQuote()` in `quote.service.ts`, which sends `POST /api/quotes`.

/quotes-web/src/app/quotes/quote-create-signal.component.ts :

```ts
import { Component, DestroyRef, Injector, afterNextRender, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { HttpErrorResponse } from '@angular/common/http';
import { FieldState, FormField, form, readonly, submit, validate } from '@angular/forms/signals';
import { firstValueFrom } from 'rxjs';
import { AuthService } from '../auth/auth.service';
import { SignInComponent } from '../auth/sign-in.component';
import { describeCreateError } from './quote-create.component';
import { CreateQuoteRequest, MAX_AUTHOR_LENGTH, MAX_TEXT_LENGTH } from './quote.models';
import { QuoteService } from './quote.service';

interface ApiError {
  field: keyof CreateQuoteRequest;
  message: string;
  value: string;
}

const EMPTY_QUOTE: CreateQuoteRequest = { author: '', text: '' };

/**
 * The same form as QuoteCreateComponent, built with Signal Forms.
 * Signal Forms is EXPERIMENTAL in Angular 21: its API can still change.
 */
@Component({
  selector: 'app-quote-create-signal',
  imports: [FormField, SignInComponent],
  templateUrl: './quote-create-signal.component.html',
  styleUrl: '../shared/form.css',
})
export class QuoteCreateSignalComponent {
  private readonly quoteService = inject(QuoteService);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);

  /** The form data is a normal signal, with the exact body of POST /api/quotes. */
  private readonly model = signal<CreateQuoteRequest>(EMPTY_QUOTE);

  /**
   * The message of a 400 from the API, for one field and the value that was rejected.
   * Errors returned from submit() are not used: they stay until THAT field changes and there is
   * no way to clear them, so they would block a new submit after editing only the other field.
   */
  private readonly apiError = signal<ApiError | null>(null);

  readonly quoteForm = form(this.model, (quote) => {
    validate(
      quote.author,
      ({ value }) =>
        checkText(value(), 'Author', MAX_AUTHOR_LENGTH) ?? this.apiErrorOf('author', value()),
    );
    validate(
      quote.text,
      ({ value }) =>
        checkText(value(), 'Quote text', MAX_TEXT_LENGTH) ?? this.apiErrorOf('text', value()),
    );
    readonly(quote, ({ state }) => state.submitting()); // no typing while saving
  });

  /** Problems that belong to no single field: 401, 403, 500, API not reachable. */
  readonly generalError = signal<string | null>(null);
  readonly signInExpired = signal(false);
  readonly savedId = signal<number | null>(null);

  constructor() {
    afterNextRender(() => this.quoteForm.author().focusBoundControl());
  }

  continueAfterSignIn(): void {
    this.signInExpired.set(false);
    this.generalError.set(null);
    this.quoteForm.author().focusBoundControl();
  }

  /** The error to show, or null while the user has not touched the field. */
  errorOf(field: FieldState<string>): string | null {
    return field.touched() ? (field.errors()[0]?.message ?? null) : null;
  }

  /** Shown on the page so the pristine / dirty / touched states can be checked by eye. */
  stateOf(field: FieldState<string>): string {
    return [
      field.dirty() ? 'dirty' : 'pristine',
      field.touched() ? 'touched' : 'untouched',
      field.invalid() ? 'invalid' : 'valid',
    ].join(', ');
  }

  statusMessage(): string {
    if (this.quoteForm().submitting()) {
      return 'Saving…';
    }
    return this.savedId() === null ? '' : `Quote #${this.savedId()} was saved.`;
  }

  save(event: Event): void {
    event.preventDefault(); // otherwise the browser reloads the page
    if (this.quoteForm().submitting()) {
      return;
    }

    this.generalError.set(null);
    this.savedId.set(null);
    this.apiError.set(null); // the API must check the new values, not the old answer

    // submit() marks every field as touched, runs onInvalid when a validator fails,
    // and keeps submitting() true until the action has finished.
    void submit(this.quoteForm, {
      action: () => this.send(),
      onInvalid: () => this.focusFirstError(),
    });
  }

  private async send(): Promise<undefined> {
    if (!this.auth.isSignedIn()) {
      this.generalError.set('Please sign in first, then submit again. Your text is kept.');
      return undefined;
    }

    const { author, text } = this.model();
    try {
      const created = await firstValueFrom(
        this.quoteService
          .createQuote({ author: author.trim(), text: text.trim() })
          .pipe(takeUntilDestroyed(this.destroyRef)),
        { defaultValue: null }, // null = the user left the page before the answer came
      );
      if (created) {
        this.quoteForm().reset(EMPTY_QUOTE); // also makes it pristine and untouched again
        this.savedId.set(created.id);
      }
      return undefined;
    } catch (error) {
      this.handleError(error as HttpErrorResponse);
      return undefined;
    }
  }

  private handleError(error: HttpErrorResponse): void {
    const errors = (error.error as { errors?: Record<string, string[]> } | null)?.errors;
    for (const field of ['author', 'text'] as const) {
      const message = errors?.[field]?.[0];
      if (error.status === 400 && message) {
        this.apiError.set({ field, message, value: this.model()[field] });
        this.focusFirstError();
        return;
      }
    }
    if (error.status === 401) {
      this.auth.clearToken();
      this.signInExpired.set(true);
    }
    this.generalError.set(describeCreateError(error));
  }

  /** Used inside the validators, so the error disappears as soon as the value changes. */
  private apiErrorOf(field: keyof CreateQuoteRequest, value: string) {
    const error = this.apiError();
    return error?.field === field && error.value === value
      ? { kind: 'server', message: error.message }
      : undefined;
  }

  private focusFirstError(): void {
    // After the render, so the error text is there when the screen reader reads the field.
    afterNextRender(
      () => {
        const { author, text } = this.quoteForm;
        (author().invalid() ? author() : text()).focusBoundControl();
      },
      { injector: this.injector },
    );
  }
}

/** Same rule as Quote.Create in the API: trim first, then count. */
function checkText(value: string, label: string, max: number) {
  const length = value.trim().length;
  if (length === 0) {
    return { kind: 'required', message: `${label} is required.` };
  }
  if (length > max) {
    return {
      kind: 'tooLong',
      message: `${label} must be at most ${max} characters. It has ${length} now.`,
    };
  }
  return undefined;
}
```

/quotes-web/src/app/quotes/quote-create-signal.component.html :

```html
<h1>Create a quote (Signal Forms)</h1>

@if (generalError(); as message) {
  <p class="general-error" role="alert">{{ message }}</p>
}

<!-- Shown here, because switching to the sign-in view would throw away the typed quote. -->
@if (signInExpired()) {
  <h2>Sign in again</h2>
  <app-sign-in (signedIn)="continueAfterSignIn()" />
}

<div class="form-card">
  <p>Both fields are required.</p>

  <form novalidate (submit)="save($event)">
    <div class="field">
      <label for="signal-author">Author</label>
      <input
        id="signal-author"
        type="text"
        [formField]="quoteForm.author"
        autocomplete="off"
        aria-required="true"
        [attr.aria-invalid]="errorOf(quoteForm.author()) ? 'true' : null"
        [attr.aria-describedby]="errorOf(quoteForm.author()) ? 'signal-author-error' : null"
      />
      <div class="error-slot">
        @if (errorOf(quoteForm.author()); as message) {
          <p class="field-error" id="signal-author-error">{{ message }}</p>
        }
      </div>
    </div>

    <div class="field">
      <label for="signal-text">Quote text</label>
      <textarea
        id="signal-text"
        rows="4"
        [formField]="quoteForm.text"
        aria-required="true"
        [attr.aria-invalid]="errorOf(quoteForm.text()) ? 'true' : null"
        [attr.aria-describedby]="errorOf(quoteForm.text()) ? 'signal-text-error' : null"
      ></textarea>
      <div class="error-slot">
        @if (errorOf(quoteForm.text()); as message) {
          <p class="field-error" id="signal-text-error">{{ message }}</p>
        }
      </div>
    </div>

    <button type="submit" [attr.aria-disabled]="quoteForm().submitting() ? 'true' : null">
      Create quote
    </button>
    <!-- Always in the page: screen readers announce a CHANGE inside an existing status area. -->
    <p class="status" role="status">{{ statusMessage() }}</p>
  </form>

  <p class="form-state">
    Author: {{ stateOf(quoteForm.author()) }}<br />
    Quote text: {{ stateOf(quoteForm.text()) }}
  </p>
</div>
```
