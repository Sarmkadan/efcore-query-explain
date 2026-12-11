using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace EfCore.QueryExplain;

/// <summary>
/// Builds a <c>CREATE INDEX</c> suggestion from the columns that appear in the WHERE clause of a SQL command.
/// </summary>
public static class IndexSuggestionBuilder
{
    // The shortest identifier limit among the supported providers (PostgreSQL NAMEDATALEN - 1, in bytes).
    private const int MaxIdentifierLength = 63;
    private const int HashSuffixLength = 8;

    // A bare, "double-quoted" or [bracketed] identifier.
    private const string Identifier = @"""[^""]+""|\[[^\]]+\]|\w+";

    private static readonly Regex WhereClause = new(
        @"\bWHERE\b(?<where>.*?)(?=\s(?:ORDER\s+BY|GROUP\s+BY|LIMIT|OFFSET)\b|\z)",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex TableAlias = new(
        $@"\b(?:FROM|JOIN)\s+(?:(?<schema>{Identifier})\s*\.\s*)?(?<table>{Identifier})\s+AS\s+(?<alias>{Identifier})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ColumnPredicate = new(
        $@"(?:(?<qualifier>{Identifier})\s*\.\s*)?(?<column>{Identifier})\s*(?:<>|!=|>=|<=|=|>|<|\bIN\b|\bLIKE\b|\bIS\s+(?:NOT\s+)?NULL\b|\bBETWEEN\b)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex InvalidIndexNameChars = new(
        "[^A-Za-z0-9_]",
        RegexOptions.Compiled);

    /// <summary>
    /// Builds a <c>CREATE INDEX</c> statement over the WHERE-clause columns of <paramref name="table"/>,
    /// quoting identifiers with double quotes.
    /// </summary>
    /// <param name="commandText">The SQL text of the command.</param>
    /// <param name="table">The table to index.</param>
    /// <returns>The suggested statement, or <c>null</c> when no WHERE-clause columns belong to <paramref name="table"/>.</returns>
    public static string? Build(string commandText, string table) =>
        BuildCore(commandText, table, schema: null, useBrackets: false);

    /// <summary>
    /// Builds a <c>CREATE INDEX</c> statement over the WHERE-clause columns of <paramref name="table"/>,
    /// quoting identifiers with <c>[brackets]</c> for SQL Server and double quotes otherwise.
    /// </summary>
    /// <param name="commandText">The SQL text of the command.</param>
    /// <param name="table">The table to index.</param>
    /// <param name="providerName">The EF Core provider name (e.g. <c>Microsoft.EntityFrameworkCore.SqlServer</c>).</param>
    /// <returns>The suggested statement, or <c>null</c> when no WHERE-clause columns belong to <paramref name="table"/>.</returns>
    public static string? Build(string commandText, string table, string providerName) =>
        Build(commandText, table, schema: null, providerName);

    /// <summary>
    /// Builds a <c>CREATE INDEX</c> statement over the WHERE-clause columns of <paramref name="table"/> in
    /// <paramref name="schema"/>, quoting identifiers with <c>[brackets]</c> for SQL Server and double quotes otherwise.
    /// </summary>
    /// <param name="commandText">The SQL text of the command.</param>
    /// <param name="table">The table to index, without its schema.</param>
    /// <param name="schema">The schema that owns <paramref name="table"/>, or <c>null</c> to target the table unqualified.</param>
    /// <param name="providerName">The EF Core provider name (e.g. <c>Microsoft.EntityFrameworkCore.SqlServer</c>).</param>
    /// <returns>
    /// The suggested statement, or <c>null</c> when no WHERE-clause columns belong to <paramref name="table"/>.
    /// The index name is at most 63 characters; longer names are shortened and end with an 8-character hash.
    /// </returns>
    public static string? Build(string commandText, string table, string? schema, string providerName)
    {
        ArgumentNullException.ThrowIfNull(providerName);

        return BuildCore(
            commandText,
            table,
            schema,
            useBrackets: providerName.Contains("SqlServer", StringComparison.OrdinalIgnoreCase));
    }

    private static string? BuildCore(string commandText, string table, string? schema, bool useBrackets)
    {
        ArgumentNullException.ThrowIfNull(commandText);
        ArgumentNullException.ThrowIfNull(table);

        var columns = FindWhereColumns(commandText, table, schema);
        if (columns.Count == 0)
        {
            return null;
        }

        var quotedColumns = string.Join(", ", columns.Select(c => Quote(c, useBrackets)));
        var indexName = Quote(ToIndexName($"IX_{table}_{string.Join("_", columns)}"), useBrackets);
        var target = schema is null
            ? Quote(table, useBrackets)
            : $"{Quote(schema, useBrackets)}.{Quote(table, useBrackets)}";

        return $"CREATE INDEX {indexName} ON {target} ({quotedColumns});";
    }

    private static List<string> FindWhereColumns(string commandText, string table, string? schema)
    {
        var where = WhereClause.Match(commandText);
        if (!where.Success)
        {
            return [];
        }

        // Qualifiers may be the table name itself or any alias EF Core bound to it in FROM/JOIN.
        var qualifiers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { table };
        foreach (Match alias in TableAlias.Matches(commandText))
        {
            if (!Unquote(alias.Groups["table"].Value).Equals(table, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // An unqualified FROM item is accepted for any schema; an explicit, different schema is not.
            var aliasSchema = alias.Groups["schema"];
            if (schema is not null &&
                aliasSchema.Success &&
                !Unquote(aliasSchema.Value).Equals(schema, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            qualifiers.Add(Unquote(alias.Groups["alias"].Value));
        }

        var columns = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match predicate in ColumnPredicate.Matches(where.Groups["where"].Value))
        {
            var qualifier = predicate.Groups["qualifier"];
            if (qualifier.Success && !qualifiers.Contains(Unquote(qualifier.Value)))
            {
                continue;
            }

            var column = Unquote(predicate.Groups["column"].Value);
            if (seen.Add(column))
            {
                columns.Add(column);
            }
        }

        return columns;
    }

    /// <summary>
    /// Replaces characters outside <c>[A-Za-z0-9_]</c> and shortens the result to the identifier limit.
    /// Shortened names keep a prefix and end with a hash of the unmodified name, so distinct long names stay distinct.
    /// </summary>
    private static string ToIndexName(string rawName)
    {
        var cleaned = InvalidIndexNameChars.Replace(rawName, "_");
        if (cleaned.Length <= MaxIdentifierLength)
        {
            return cleaned;
        }

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawName)))[..HashSuffixLength]
            .ToLowerInvariant();
        var prefixLength = MaxIdentifierLength - HashSuffixLength - 1;

        return $"{cleaned[..prefixLength]}_{hash}";
    }

    private static string Quote(string identifier, bool useBrackets) => useBrackets
        ? $"[{identifier.Replace("]", "]]", StringComparison.Ordinal)}]"
        : $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    private static string Unquote(string identifier) => identifier.Trim('"', '[', ']');
}
