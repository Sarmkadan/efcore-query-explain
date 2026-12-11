namespace EfCore.QueryExplain;

/// <summary>
/// Default <see cref="IQueryAnalyzer"/> that reports full-table scans over large estimated row counts
/// as missing-index candidates.
/// </summary>
public sealed class SequentialScanAnalyzer : IQueryAnalyzer
{
    /// <inheritdoc />
    public IReadOnlyList<QueryFinding> Analyze(QueryPlan plan, QueryExplainOptions options)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(options);

        if (!options.SuggestIndexes)
        {
            return [];
        }

        var findings = new List<QueryFinding>();

        foreach (var node in plan.Scans())
        {
            if (node.Table is null)
            {
                continue;
            }

            FindingSeverity severity;
            string message;

            if (node.EstimatedRows is { } rows)
            {
                if (rows < options.ScanRowThreshold)
                {
                    continue;
                }

                severity = rows >= 10 * options.ScanRowThreshold
                    ? FindingSeverity.Error
                    : FindingSeverity.Warning;

                message = $"{node.Operation} on \"{node.Table}\" (est. {rows} rows)";
            }
            else
            {
                if (!options.ReportScansWithoutEstimates)
                {
                    continue;
                }

                severity = FindingSeverity.Warning;
                message = $"{node.Operation} on \"{node.Table}\" (size unknown: no row estimate)";
            }

            var suggestedSql = IndexSuggestionBuilder.Build(plan.CommandText, node.Table, node.Schema, plan.Provider);

            // Without an estimate, only a scan whose WHERE clause filters this table is worth flagging.
            if (node.EstimatedRows is null && suggestedSql is null)
            {
                continue;
            }

            findings.Add(new QueryFinding(
                FindingKind.MissingIndex,
                severity,
                message,
                plan.CommandText,
                suggestedSql));
        }

        return findings;
    }
}
