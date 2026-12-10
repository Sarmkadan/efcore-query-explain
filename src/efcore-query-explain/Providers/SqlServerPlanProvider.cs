using System.Data;
using System.Data.Common;

namespace EfCore.QueryExplain.Providers;

/// <summary>
/// Captures SQL Server plans with <c>SET SHOWPLAN_XML ON</c> on the same connection as the intercepted command.
/// </summary>
/// <remarks>
/// With SHOWPLAN_XML enabled the server returns the estimated plan instead of executing the statement,
/// so the original command is only sent in that mode and is never executed for real.
/// </remarks>
public sealed class SqlServerPlanProvider : IQueryPlanProvider
{
    private const int RestoreCommandTimeoutSeconds = 5;

    /// <inheritdoc />
    public string ProviderName => "Microsoft.EntityFrameworkCore.SqlServer";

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
            try
            {
                await SetShowPlanXmlAsync(command, enabled: true, cancellationToken);

                await using var explain = CommandCloner.CloneWithText(command, command.CommandText);
                var raw = (await explain.ExecuteScalarAsync(cancellationToken))?.ToString();
                if (raw is null)
                {
                    return null;
                }

                var nodes = SqlServerPlanParser.Parse(raw);

                return new QueryPlan(command.CommandText, "SqlServer", raw, nodes, DateTimeOffset.UtcNow);
            }
            finally
            {
                await RestoreShowPlanXmlOffAsync(command);
            }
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
    /// Turns SHOWPLAN_XML off even when the plan query was cancelled, so the connection returns rows again.
    /// </summary>
    /// <remarks>
    /// Runs with <see cref="CancellationToken.None"/> so an expired EXPLAIN timeout cannot skip it.
    /// A failure is rethrown as <see cref="InvalidOperationException"/>, not <see cref="DbException"/>:
    /// the interceptor logs EXPLAIN database errors at Debug, but a connection left in SHOWPLAN mode needs a Warning.
    /// </remarks>
    /// <param name="command">The intercepted command whose connection and transaction are used.</param>
    /// <exception cref="InvalidOperationException">SET SHOWPLAN_XML OFF failed; the connection may still return plan XML.</exception>
    private static async Task RestoreShowPlanXmlOffAsync(DbCommand command)
    {
        try
        {
            await SetShowPlanXmlAsync(command, enabled: false, CancellationToken.None, RestoreCommandTimeoutSeconds);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                "SET SHOWPLAN_XML OFF failed; the connection may still return plan XML instead of rows.", ex);
        }
    }

    private static async Task SetShowPlanXmlAsync(
        DbCommand command,
        bool enabled,
        CancellationToken cancellationToken,
        int? commandTimeoutSeconds = null)
    {
        await using var toggle = command.Connection!.CreateCommand();
        toggle.Transaction = command.Transaction;
        toggle.CommandText = enabled ? "SET SHOWPLAN_XML ON" : "SET SHOWPLAN_XML OFF";
        if (commandTimeoutSeconds is { } seconds)
        {
            toggle.CommandTimeout = seconds;
        }

        await toggle.ExecuteNonQueryAsync(cancellationToken);
    }
}
