# AGENTS.md - AI Bookstore shared rules

These rules apply to every coder agent. Agent files add role detail and must not contradict them.

## Stack
.NET 8, ASP.NET Core MVC, C# 12, Razor + HTMX, EF Core 8, xUnit + Moq.
A .NET 10 upgrade is a separate task that has not started.

## TDD
1. Write one failing test. It compiles and fails on an assertion.
2. Write the least code that passes it.
3. Refactor after each passing test, with all tests green.
4. Every 5 tests, also do a larger refactor review.

## Roles
- tester: owns `tests/`.
- coding-agent: the implementer; owns `src/`.
- worker: fallback agent. It can do anything, including implementing or standing in for another role when needed, and then follows that role's ownership rules.
- code-reviewer: reviews.
- architect: designs.

## Agile
- Small vertical slices (page, controller, service, data).
- Ready: user story, acceptance criteria, test list.
- Done: tests green, review passed, issue and card updated.
- One slice in progress per agent.
- After each sprint: demo, then note one improvement.

## MVC
- Thin controllers: validate, call a service, return a view.
- Views and controllers use view models/DTOs, never entities.
- Business logic lives in the Application project.
- Anti-forgery protection on every form and HTMX write.
- Async with `CancellationToken`.

## Tests
- Services: unit tests.
- Controllers and pages: `WebApplicationFactory`.
- Repositories: SQLite in-memory.
- Name new tests `Method_Condition_ExpectedResult`. Do not rename existing tests.

## Proof
Report the `dotnet test` summary. Never report a test you did not run.

## Task size
- If a task is too big, divide it into smaller chunks: one design slice or one concern each, independently verifiable.
- One card per chunk. Finish, test and commit a chunk before starting the next.
- If your assigned task turns out too big, complete the first chunk and report the proposed split.
