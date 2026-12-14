# RMS project rules

## How to work
- Read the relevant files first. Before changing anything, confirm each bug exists as
  described. If the code differs from the description, say what you found and adapt
  sensibly instead of guessing silently.
- Stay in scope: change only what the prompt asks. If you spot other bugs, list them at
  the end of your summary; do not fix them.
- Never print secret values (connection strings, JWT keys, passwords).
- Do not run the app or call HTTP endpoints unless I ask.
- When done: run dotnet build, fix errors, then summarise what changed and any
  assumptions made.
- Do not run git commit or git push unless I explicitly ask.
- Never use "git add ." or "git add -A" without showing me git status first. .idea/,
  bin/, obj/ and any file containing secrets must never be staged.

## Project conventions
- Entity namespace is RMS.Domain.DEntities.
- Entities with non-standard key names need an explicit HasKey() in RMSDbContext.
- Primary keys that hold business values (InvoiceCounter.Year, counter BusinessDate) need
  .ValueGeneratedNever(), otherwise SQL Server makes them IDENTITY and explicit inserts fail.
- Money is calculated on the server only; never trust totals from the client.
- Every new service must be registered in Program.cs. After adding one, check that every
  injected interface has a registration.

## Migrations
- Run from the solution root:
  dotnet ef migrations add <Name> --project RMS.Infrastructure --startup-project RMS.API
- Before creating a migration, run dotnet ef migrations has-pending-model-changes and read the
  generated Up(). List every operation not related to the task, and stop for my approval if there
  are any (especially DeleteData, DropColumn, DropTable).
- Never remove HasData seed entries unless I ask.
- Never hand-write a migration without its .Designer.cs: EF ignores it.
- Never run "migrations remove" on an applied migration.
- Do not run "dotnet ef database update". Show the SQL with "dotnet ef migrations script"
  and I will apply it.

## Transactions
- Retry is NOT enabled on the SQL Server connection (UseSqlServer has no
  EnableRetryOnFailure). Manual transactions (BeginTransactionAsync) are plain calls today.
- If EnableRetryOnFailure is ever turned on, every manual transaction must be wrapped in
  _db.Database.CreateExecutionStrategy().ExecuteAsync(...) at the same time.
- Number services (invoice, daily order, daily KOT) must join an open transaction when
  _db.Database.CurrentTransaction is not null, not start a nested one.