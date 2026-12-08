I want to practice refactoring a legacy ASP.NET Core application. Can you help me generate a deliberately messy OrderController.cs file for an ASP.NET Core 10 Web API using C# and Entity Framework Core?

Imagine this code was written by a developer two years ago. It should look like code that might exist in a real company project, but it should have several design and coding problems.

Here is what I need:

- Make the file approximately 300 lines long.
- Implement one large POST /api/orders action that handles the complete order creation process.
- Keep business logic, database operations, validation, calculations and HTTP responses all inside that controller action.
- Include exactly four empty catch blocks that silently ignore exceptions.
- Use synchronous EF Core methods like SaveChanges() and FirstOrDefault() inside an async action.
- Return object instead of proper typed responses.
- Add a couple of subtle bugs, including an off-by-one error and a possible null reference exception.
- Include duplicated code, magic numbers, unclear variable names and inconsistent validation.
- Access DbContext directly from the controller. Do not create service or repository classes.
- Include realistic order details such as customer ID, product ID, quantity, price, total amount, order status and creation date.
- Do not write any unit tests or integration tests.

Please keep the code realistic and reasonably compilable, but don't correct any of these problems.

I want only the original OrderController.cs file. Please don't refactor, explain, optimize or fix anything yet. I will review the code and identify the problems myself before doing the refactoring.

Save the generated code as OrderController.cs.