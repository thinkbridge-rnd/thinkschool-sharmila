# WHY.md – Rich Quote Model

Before this piece, my Quote class only had public get and set properties. The checks for author and text were in CreateQuoteValidator, and that only ran in the POST endpoint. So any other code could create a Quote with an empty author or change quote.Text at any time, and nothing would stop it.

What the rich model gave me:

1. The rules are in one place. Quote.Create is the only way to make a quote, so a quote with empty text or more than 1000 characters can never exist, even from a seed script or a test.
2. Text cannot be changed after it is created. The setter is private, so writing quote.Text = "..." gives a compile error.
3. Delete does not remove the row anymore, it only sets IsDeleted. Before, deleting a quote left collections pointing to a quote that did not exist.
4. I also noticed the old validator allowed only 100 characters for author, but the rule is 200. With one place for the rules, this cannot happen again.

Bug example: if someone added a PATCH endpoint to fix typos and wrote quote.Text = request.Text, the anemic version would save an empty text, and the quote would change in every collection. The rich version does not even compile.
