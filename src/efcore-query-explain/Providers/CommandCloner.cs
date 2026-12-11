using System.Data.Common;

namespace EfCore.QueryExplain.Providers;

/// <summary>
/// Creates helper commands that run on the same connection and transaction as an intercepted command.
/// </summary>
internal static class CommandCloner
{
    /// <summary>
    /// Creates a command on the source connection with the source transaction, the given text and copies of the source parameters.
    /// </summary>
    /// <param name="source">The intercepted command to copy connection, transaction and parameters from. It is not modified.</param>
    /// <param name="newText">The SQL text for the new command.</param>
    /// <returns>A new command the caller must dispose.</returns>
    /// <exception cref="InvalidOperationException">The source command has no connection.</exception>
    internal static DbCommand CloneWithText(DbCommand source, string newText)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(newText);

        var connection = source.Connection
            ?? throw new InvalidOperationException("The source command has no connection to clone the EXPLAIN command on.");

        var clone = connection.CreateCommand();
        clone.Transaction = source.Transaction;
        clone.CommandText = newText;
        clone.CommandTimeout = source.CommandTimeout;

        foreach (DbParameter parameter in source.Parameters)
        {
            var copy = clone.CreateParameter();
            copy.ParameterName = parameter.ParameterName;
            copy.Value = parameter.Value;
            copy.DbType = parameter.DbType;
            copy.Direction = parameter.Direction;
            copy.Size = parameter.Size;
            copy.IsNullable = parameter.IsNullable;
            copy.Precision = parameter.Precision;
            copy.Scale = parameter.Scale;
            clone.Parameters.Add(copy);
        }

        return clone;
    }
}
