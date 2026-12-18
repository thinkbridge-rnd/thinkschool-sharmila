# Week 1 reflection - my notes before writing

Send to: sai@zpqv.com
Subject: Sharmila Bhosale week-1 reflection
Length: about 500 words (or a 3-minute voice memo). Write it in my own words.

## 1. What did AI accelerate the most? (one specific piece, refactor or test)

Facts from my week to choose from:
- Day 1 piece 5: Claude Code moved the OrderService validation into IOrderRule classes;
  a new rule became one class + one line, and the old tests still passed.
- Day 1 piece 5: Copilot wrote a full test from one comment, using my existing helpers.
- Day 5 piece 1: finding the N+1 query: 31 SQL calls and 1.66 s -> 2 calls and about 100 ms.
- Day 5 piece 4: Bicep + azd for the Container App.

## 2. Where did AI suggest something subtly wrong? How did I catch it?

- Copilot left out [Fact]: the code compiled, but xUnit would silently skip the test.
  Caught by reading the diff.
- Claude's first refactor: summing quantities as int could overflow (500 instead of 400), and
  an inactive product with low stock got two errors. Caught in review.
- Scopes: RequireClaim("scope", "quotes.write") compares the whole string, so it fails when a
  token has two scopes ("quotes.read quotes.write"). Had to split the string (QuoteScopes.Has).
- KQL: operation_Name is empty on dependency rows, so the first query showed no endpoint name.
- (Did any of these come from AI, or from me? Only claim the ones that really came from AI.)

## 3. Weakest competency + plan before Week 2

Week list: "Don't ship what you can't explain", Claude Code (agentic), GitHub Copilot flow,
code review etiquette, communicating tradeoffs.
- Which one, and why (one honest example)?
- Plan: 2-3 concrete actions with a time, e.g. "explain every file of piece X out loud without
  looking at the code", "review one classmate PR per day with one question and one suggestion".

## 4. What surprised me about the pace?

- Before this week I had no .NET / API experience; in 6 days: EF Core, JWT + refresh tokens,
  Entra ID, policies, tests with Testcontainers, Serilog, OpenTelemetry, App Insights, Azure,
  Polly.
- What was slow even with AI: setup problems (user-secrets not loading outside Development,
  Azure tenant errors, one Container Apps environment per subscription), waiting for telemetry.

## Optional extra credit (a line or two each)

- What did I learn this session? e.g. a test that passes locally proves nothing about the
  deployed app: the live API had no user to log in with and was still running older code.
- What would break this? pick 1-2 from SMOKE_TEST_NOTES.md "What feels fragile".
