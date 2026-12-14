using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using RMS.Infrastructure.Data;

namespace RMS.Tests.Support;

// The production model on SQLite, in memory, one private database per test class instance.
// Nothing here reads appsettings, a connection string or the network.
public sealed class SqliteTestDb : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public SqliteTestDb()
    {
        _connection.Open();
        using (var db = Create())
            db.Database.EnsureCreated();   // creates the schema, including the seed rows of the model
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "PRAGMA foreign_keys = OFF;";   // tests seed only the rows they care about
        cmd.ExecuteNonQuery();
    }

    // A new context on the same database (a fresh change tracker, like a new request).
    public RMSDbContext Create(params IInterceptor[] extra) =>
        new TestRmsDbContext(new DbContextOptionsBuilder<RMSDbContext>().UseSqlite(_connection)
            .AddInterceptors(new StripLockHints()).AddInterceptors(extra).Options);

    public void Dispose() => _connection.Dispose();
}

// SQLite cannot parse SQL Server's row-lock hints, so they are removed from raw SQL in tests.
// The tests therefore cover the logic around a lock, not the locking itself.
internal sealed class StripLockHints : DbCommandInterceptor
{
    private static void Strip(DbCommand command) =>
        command.CommandText = command.CommandText.Replace("WITH (UPDLOCK, ROWLOCK)", string.Empty);

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Strip(command);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Strip(command);
        return new(result);
    }
}

// Test-only subclass: SQL Server fills "rowversion" columns itself, SQLite cannot, so those columns
// become ordinary columns here. Everything else in the model is the production model unchanged.
internal sealed class TestRmsDbContext : RMSDbContext
{
    public TestRmsDbContext(DbContextOptions<RMSDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        foreach (var entity in modelBuilder.Model.GetEntityTypes().Where(e => e.BaseType == null))
            foreach (var p in entity.GetProperties()
                         .Where(p => p.IsConcurrencyToken && p.ValueGenerated == ValueGenerated.OnAddOrUpdate)
                         .ToList())
            {
                p.IsConcurrencyToken = false;
                p.ValueGenerated = ValueGenerated.Never;
            }
    }
}
