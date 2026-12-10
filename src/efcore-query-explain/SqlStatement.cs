namespace EfCore.QueryExplain;

/// <summary>
/// Classifies SQL command text for the EXPLAIN pipeline. Shared by the interceptor and the plan providers.
/// </summary>
internal static class SqlStatement
{
    /// <summary>
    /// Returns <c>true</c> when the first keyword of <paramref name="commandText"/> is <c>SELECT</c> or <c>WITH</c>
    /// (case-insensitive), after any leading whitespace and SQL comments.
    /// </summary>
    /// <remarks>
    /// Recognizes <c>--</c> line comments and <c>/* */</c> block comments. Block comments do not nest, which matches
    /// SQLite; an unterminated block comment leaves nothing to classify and returns <c>false</c>.
    /// </remarks>
    /// <param name="commandText">The SQL text of the command; <c>null</c> returns <c>false</c>.</param>
    internal static bool IsReadQuery(string? commandText)
    {
        if (commandText is null)
        {
            return false;
        }

        var start = SkipLeadingTrivia(commandText);
        return StartsWithKeyword(commandText, start, "SELECT") || StartsWithKeyword(commandText, start, "WITH");
    }

    /// <summary>
    /// Returns the index of the first character that is neither whitespace nor part of a leading comment.
    /// </summary>
    /// <param name="sql">The SQL text to scan.</param>
    private static int SkipLeadingTrivia(string sql)
    {
        var index = 0;
        while (index < sql.Length)
        {
            if (char.IsWhiteSpace(sql[index]))
            {
                index++;
            }
            else if (IsAt(sql, index, "--"))
            {
                var newline = sql.IndexOf('\n', index + 2);
                if (newline < 0)
                {
                    return sql.Length;
                }

                index = newline + 1;
            }
            else if (IsAt(sql, index, "/*"))
            {
                var close = sql.IndexOf("*/", index + 2, StringComparison.Ordinal);
                if (close < 0)
                {
                    return sql.Length;
                }

                index = close + 2;
            }
            else
            {
                break;
            }
        }

        return index;
    }

    /// <summary>
    /// Returns <c>true</c> when <paramref name="sql"/> has <paramref name="token"/> at <paramref name="index"/>.
    /// </summary>
    /// <param name="sql">The SQL text to inspect.</param>
    /// <param name="index">The offset to compare at.</param>
    /// <param name="token">The two-character marker to look for.</param>
    private static bool IsAt(string sql, int index, string token) =>
        index + token.Length <= sql.Length && string.CompareOrdinal(sql, index, token, 0, token.Length) == 0;

    /// <summary>
    /// Returns <c>true</c> when <paramref name="keyword"/> occurs at <paramref name="start"/> as a whole word,
    /// so that <c>SELECTED</c> or <c>WITHDRAW</c> do not match.
    /// </summary>
    /// <param name="sql">The SQL text to inspect.</param>
    /// <param name="start">The offset where the keyword must begin.</param>
    /// <param name="keyword">The upper-case keyword to match case-insensitively.</param>
    private static bool StartsWithKeyword(string sql, int start, string keyword)
    {
        var end = start + keyword.Length;
        if (end > sql.Length ||
            string.Compare(sql, start, keyword, 0, keyword.Length, StringComparison.OrdinalIgnoreCase) != 0)
        {
            return false;
        }

        return end == sql.Length || !(char.IsLetterOrDigit(sql[end]) || sql[end] == '_');
    }
}
