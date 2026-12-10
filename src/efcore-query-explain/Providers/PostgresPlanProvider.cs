using System.Data;
using System.Data.Common;

namespace EfCore.QueryExplain.Providers;

/// <summary>
/// Captures PostgreSQL plans with <c>EXPLAIN (FORMAT JSON)</c> on the same connection as the intercepted command.
/// </summary>
/// <remarks>
/// The original command is never executed or modified; only a cloned <c>EXPLAIN</c> command is run.
/// </remarks>
public sealed class PostgresPlanProvider : IQueryPlanProvider
{
    /// <inheritdoc />
    public string ProviderName => "Npgsql.EntityFrameworkCore.PostgreSQL";

    /// <inheritdoc />
    public async Task<QueryPlan?> ExplainAsync(DbCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var connection = command.Connection ?? throw new InvalidOperationException("Command has no connection");

        var sql = command.CommandText.Trim();
        if (!sql.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) &&
            !sql.StartsWith("WITH", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var openedHere = connection.State != ConnectionState.Open;
        if (openedHere)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            var raw = (await ExecuteExplainAsync(command, "EXPLAIN (FORMAT JSON) " + command.CommandText, cancellationToken))?.ToString();
            if (raw is null)
            {
                return null;
            }

            var nodes = PostgresPlanParser.Parse(raw);

            return new QueryPlan(command.CommandText, "Npgsql", raw, nodes, DateTimeOffset.UtcNow);
        }
        finally
        {
            if (openedHere)
            {
                await connection.CloseAsync();
            }
        }
    }

    /// <summary>
    /// Runs the EXPLAIN text on the command's transaction. Inside a transaction, a failed statement aborts the
    /// whole transaction on PostgreSQL, so the call is wrapped in a savepoint that is rolled back on any exception.
    /// </summary>
    private static async Task<object?> ExecuteExplainAsync(DbCommand command, string explainText, CancellationToken cancellationToken)
    {
        await using var explain = CommandCloner.CloneWithText(command, explainText);

        var transaction = command.Transaction;
        if (transaction is null)
        {
            return await explain.ExecuteScalarAsync(cancellationToken);
        }

        var savepoint = "query_explain_" + Guid.NewGuid().ToString("N");
        await transaction.SaveAsync(savepoint, cancellationToken);

        object? result;
        try
        {
            result = await explain.ExecuteScalarAsync(cancellationToken);
        }
        catch
        {
            // CancellationToken.None: a timed-out EXPLAIN must still restore the user's transaction.
            await transaction.RollbackAsync(savepoint, CancellationToken.None);
            throw;
        }

        await transaction.ReleaseAsync(savepoint, cancellationToken);
        return result;
    }
}
