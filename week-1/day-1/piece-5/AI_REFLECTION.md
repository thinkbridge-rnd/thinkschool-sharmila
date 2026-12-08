# AI_REFLECTION — Day 1, Piece 5
What Claude got right:

The messiest part of my Piece 4 code was the validation in
OrderService. The checks were split across ValidateCustomer, ValidateItemList,
TryGetValidProduct and a stock `if` inside the price loop. Claude moved each check into its
own IOrderRule class. Now a new rule is one new class plus one line in
OrderRuleRegistration, and OrderService does not change. It kept all error messages the same,
so my old tests still passed.

Where I caught bugs.

The first version had real bugs that only showed up in review.
Adding up quantities as int could overflow and return a 500 instead of a 400. An inactive product with low stock got two errors instead of one. The fix then copied the quantity and product checks into StockAvailableRule, so Claude Code's second review moved them into a shared ValidLines.

Where I pushed back:

The review also wanted me to change MaxDistinctItems and three small items. I said no, because they came from Piece 4 and changing them changes API behaviour.
After two reviews I stopped. I decide the scope, not the AI

What Copilot saved me?

From one comment it wrote a full test in seconds, using my existing helpers and the correct error message.

Where Copilot was subtly wrong?
It left out [Fact]. The code compiled, but xUnit would
silently skip the test. I only caught it by reading the code.

2 AM IST, prod is down. I would reach for Claude Code first, because it's already in my editor and fast for a small fix.I go with this because it read the whole service and logs and the tests together and explain what is happening.
