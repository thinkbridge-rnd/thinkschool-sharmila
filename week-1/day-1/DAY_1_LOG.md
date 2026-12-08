Piece 1 – Development Tools Setup

Start: 10:11 AM · End: 11:50 AM · Status: Done

What I learned

How to install and configure the required development tools.
How to check tool versions and understand compatibility between different tools.

Challenges faced

Node.js and npm were already installed on my PC, but the system could not find npm. I fixed this by repairing the Node.js installation.

Piece 2 – C# and TypeScript Projects, Git and GitHub

Start: 12:05 PM · End: 1:10 PM · Status: Done

What I learned

How to create C# and TypeScript projects and read their project structure and configuration files.
Git and GitHub basics: initializing a repository, tracking changes, committing code and pushing only the required files.
How to use a .gitignore file to leave out folders like bin and obj.

Challenges faced

Understanding how C# and TypeScript projects are structured differently.
Organizing the folders and uploading only the required files to GitHub. I solved this with Git commands and .gitignore.
Piece 3 – Quotes REST API with EF Core and SQLite

Start: 2:06 PM · End: 3:07 PM · Status: Done

What I learned

How to build a REST API using .NET and C#, and how endpoints handle HTTP requests.
How to use Entity Framework Core with SQLite: setting up the connection string and using migrations to create and update tables.
How to organize API code with repositories, extension methods and dependency injection.
How to test endpoints with curl and check how data is stored and read from the database.

Challenges faced

I had no earlier hands-on experience building APIs in .NET, so at first it was hard to see how endpoints, repositories, EF Core and migrations work together.
I hit some build and configuration errors. Fixing them one by one helped me understand the whole API development process.

Piece 4 – Order API Refactoring

Start: 3:10 PM · End: 5:00 PM · Status: Done

What I learned

How to refactor an existing .NET Web API by splitting it into Controllers, Services and Repositories.
How dependency injection connects these layers, and how async database calls and cancellation tokens are used.
How to make code easier to read and maintain, and how to write and run tests to check the result. All four tests passed.

Challenges faced

Understanding the existing code and separating the business logic from the controller and database code without changing how the API behaves.
Fixing problems that came up during the refactoring and making sure all the tests still passed.

Piece 5 – AI-Assisted Refactoring and Testing

Start: 6:30 PM · End: 8:00 PM · Status: Done

What I learned so far

How to create a separate Git branch and copy an existing project into a new folder without changing the original.
The basic idea of the Strategy design pattern and how it separates business rules into different classes.
How to start using Claude Code for AI-assisted refactoring.

Challenges faced

Finding the complex business logic that could be refactored with the Strategy pattern.
Learning to use Claude Code and reviewing the AI-generated code carefully.
Making sure all changes stay in Piece 5 and do not affect Piece 4.

Piece 6

Start: 5:00 PM · End: 5:30 PM · Status: Done

What I learned: To be updated after confirming the Piece 6 task details.

Challenges faced: To be updated after completing the task.


Piece 7 – Collections Aggregate in the .NET API

Start: 5:38 PM · End: 6:20 PM · Status: Done

What I learned

How to implement the Aggregate Root pattern in C# with Entity Framework Core.
How to create a Collection entity and an immutable CollectionItem value object.
How to enforce business rules: name validation, a maximum number of items, and no duplicate quote IDs.
How to configure EF Core owned entities, create and apply migrations, add repository methods, and build endpoints to add and remove quotes from a collection.
How to test with curl and confirm that adding a duplicate quote returns a 400 ProblemDetails response.

Challenges faced

Understanding how an Aggregate Root protects business rules and how EF Core maps owned entities to database tables.