using System.Text;
using EfCore.QueryExplain.Providers;

namespace EfCore.QueryExplain.Tests;

public class PostgresPlanParserEdgeCaseTests
{
    [Fact]
    public void Parse_PlanRowsInExponentNotation_LeavesEstimatedRowsNull()
    {
        // Arrange
        const string json = """[{"Plan": {"Node Type": "Seq Scan", "Plan Rows": 1.5e3}}]""";

        // Act
        var root = Assert.Single(PostgresPlanParser.Parse(json));

        // Assert
        Assert.Null(root.EstimatedRows);
    }

    [Fact]
    public void Parse_TopLevelObjectInsteadOfArray_ReturnsEmpty()
    {
        // Arrange
        const string json = """{"Plan": {"Node Type": "Seq Scan", "Total Cost": 1.0}}""";

        // Act
        var nodes = PostgresPlanParser.Parse(json);

        // Assert
        Assert.Empty(nodes);
    }

    [Fact]
    public void Parse_PlanNestedTenLevels_MapsEveryLevel()
    {
        // Arrange
        var json = BuildNestedPlan(depth: 10);

        // Act
        var chain = new List<PlanNode>();
        var node = Assert.Single(PostgresPlanParser.Parse(json));
        chain.Add(node);
        while (node.Children.Count > 0)
        {
            node = Assert.Single(node.Children);
            chain.Add(node);
        }

        // Assert
        Assert.Equal(11, chain.Count);
        Assert.Equal("Seq Scan", chain[^1].Operation);
    }

    [Fact]
    public void Parse_PlanNestedOneThousandLevels_ReturnsEmptyWithoutOverflowingTheStack()
    {
        // Arrange
        var json = BuildNestedPlan(depth: 1000);

        // Act
        var nodes = PostgresPlanParser.Parse(json);

        // Assert
        Assert.Empty(nodes);
    }

    /// <summary>
    /// Builds <c>[{"Plan": ...}]</c> with <paramref name="depth"/> nested "Plans" levels above one leaf node.
    /// </summary>
    private static string BuildNestedPlan(int depth)
    {
        var builder = new StringBuilder("[{\"Plan\": ");
        for (var i = 0; i < depth; i++)
        {
            builder.Append("{\"Node Type\": \"Nested Loop\", \"Plans\": [");
        }

        builder.Append("{\"Node Type\": \"Seq Scan\"}");
        for (var i = 0; i < depth; i++)
        {
            builder.Append("]}");
        }

        builder.Append("}]");
        return builder.ToString();
    }
}
