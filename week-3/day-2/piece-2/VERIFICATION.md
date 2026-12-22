# Week 3 Day 2 Piece 2 - Create quote form with Signal Forms

1. My brief to the agent

Build my create-quote form again with the Signal Forms preview (`@angular/forms/signals`). Keep my reactive form, so I can compare them. Don't change my API.

- My API: `POST http://localhost:5000/api/quotes`. It needs a login token.
- Fields: `author` (required, max 200 characters) and `text` (required, max 1000 characters). No other fields.
- Only spaces should not be allowed, because my API trims the text.
- Same errors, "Saving…" message, keyboard use and accessibility as my reactive form.
- Show pristine, dirty and touched on the page, so I can check them.
- Check the installed Angular version for the real API. Don't guess.

3. Verification log

1.States : the form opens as [pristine and untouched](screenshots/1-pristine.png), with no errors. After I typed a name and left the field, Author was [dirty and touched](screenshots/2-dirty-touched.png).

2.Validators : an empty field shows its error only [after it is touched](screenshots/3-text-error.png). Submitting the empty form shows [both errors](screenshots/4-invalid.png) and the cursor goes to Author.

3. Clean Submit:  my real API saved it, ["Quote #52006 was saved."](screenshots/5-clean-submit.png), and the form went back to pristine.

4. Failed Submit: I stopped the API and submitted. It showed ["Cannot reach the Quotes API"](screenshots/6-failed-submit.png) and kept my text.

5. Bug Fixed: the first version returned the API error from `submit()`. After a 400 error on `text`, changing only `author` and submitting again did nothing, because the old error stayed on `text`. The agent's unit test showed it. Now the API error is kept in its own signal and removed before every submit.

6. If API changes: if `text` is renamed or a new required field is added, every save gives a 400 error. If the `author` max becomes 100, my form still allows 200, so I must change `MAX_AUTHOR_LENGTH`.

4. Signal Forms compared to my reactive form

Simpler:

- The form data is a normal signal with the same shape as my API body.
- `submitting()` and moving the cursor to a field are built in.
- No `FormGroup` or `FormControl`, and field names are checked by TypeScript.

Still rough:

- It is experimental, so it can change. I would not use it in production yet.
- API errors stay until that field changes, and there is no built-in way to clear them.
- The built-in `required()` allows a value that is only spaces, so I needed my own validator.
- `submit()` needs a Promise, but `HttpClient` gives an Observable, so I had to convert it.
- I still write `aria-invalid` and `aria-describedby` myself.
- It was not shorter: 189 lines, and my reactive component is 162.
