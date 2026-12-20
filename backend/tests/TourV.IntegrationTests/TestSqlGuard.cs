using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace TourV.IntegrationTests;

/// <summary>Check the live SQL session inside its transaction before EF executes a command.</summary>
internal sealed class TestSqlGuard(string server, string database) : DbCommandInterceptor
{
    private readonly string expectedServer = server.StartsWith(@".\", StringComparison.Ordinal)
        ? Environment.MachineName + server[1..] : server;

    private void Verify(DbCommand command)
    {
        var connection = command.Connection ?? throw new InvalidOperationException("Missing SQL test connection.");
        using var check = connection.CreateCommand();
        check.Transaction = command.Transaction;
        check.CommandText = "SELECT CONCAT(CONVERT(nvarchar(128),SERVERPROPERTY('ServerName')), '|', DB_NAME())";
        if (!string.Equals(check.ExecuteScalar() as string, expectedServer + "|" + database, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("SQL command target differs from the approved test database.");
    }

    public override InterceptionResult<int> NonQueryExecuting(DbCommand c, CommandEventData e, InterceptionResult<int> r)
    { Verify(c); return r; }
    public override InterceptionResult<object> ScalarExecuting(DbCommand c, CommandEventData e, InterceptionResult<object> r)
    { Verify(c); return r; }
    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand c, CommandEventData e, InterceptionResult<DbDataReader> r)
    { Verify(c); return r; }
    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand c, CommandEventData e, InterceptionResult<int> r, CancellationToken ct = default)
        => ValueTask.FromResult(NonQueryExecuting(c, e, r));
    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand c, CommandEventData e, InterceptionResult<object> r, CancellationToken ct = default)
        => ValueTask.FromResult(ScalarExecuting(c, e, r));
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand c, CommandEventData e, InterceptionResult<DbDataReader> r, CancellationToken ct = default)
        => ValueTask.FromResult(ReaderExecuting(c, e, r));
}
