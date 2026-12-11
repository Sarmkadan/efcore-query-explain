using EfCore.QueryExplain.Providers;

namespace EfCore.QueryExplain.Tests;

public class SqlitePlanParserEdgeCaseTests
{
    [Fact]
    public void Parse_WindowsLineEndings_LeavesNoCarriageReturnInDetailOrTable()
    {
        // Arrange
        const string raw = "2|0|SCAN Orders USING INDEX IX_Orders_CustomerId\r\n3|0|USE TEMP B-TREE FOR ORDER BY\r\n";

        // Act
        var nodes = SqlitePlanParser.Parse(raw);

        // Assert
        Assert.Equal(2, nodes.Count);
        Assert.Equal("SCAN", nodes[0].Operation);
        Assert.Equal("Orders", nodes[0].Table);
        Assert.Equal("IX_Orders_CustomerId", nodes[0].Index);
        Assert.Equal("USE TEMP B-TREE FOR ORDER BY", nodes[1].Operation);
    }

    [Fact]
    public void Parse_QuotedTableNameWithSpace_CapturesWholeName()
    {
        // Arrange
        const string raw = "2|0|SCAN \"Order Lines\"";

        // Act
        var node = Assert.Single(SqlitePlanParser.Parse(raw));

        // Assert
        Assert.Equal("SCAN", node.Operation);
        Assert.Equal("Order Lines", node.Table);
        Assert.Null(node.Index);
    }

    [Fact]
    public void Parse_QuotedTableNameWithIndex_CapturesWholeNameAndIndex()
    {
        // Arrange
        const string raw = "2|0|SEARCH \"Order Lines\" USING INDEX IX_OrderLines_OrderId (OrderId=?)";

        // Act
        var node = Assert.Single(SqlitePlanParser.Parse(raw));

        // Assert
        Assert.Equal("SEARCH", node.Operation);
        Assert.Equal("Order Lines", node.Table);
        Assert.Equal("IX_OrderLines_OrderId", node.Index);
    }

    [Fact]
    public void Parse_TwoRowCycleWithRootPresent_KeepsEveryRow()
    {
        // Arrange
        var rows = new[] { (1L, 0L, "SCAN Customers"), (2L, 3L, "SCAN Orders"), (3L, 2L, "SCAN Items") };

        // Act
        var nodes = SqlitePlanParser.Parse(rows);

        // Assert
        var tables = Flatten(nodes).Select(n => n.Table).OrderBy(t => t, StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "Customers", "Items", "Orders" }, tables);
    }

    [Fact]
    public void Parse_TwoRowCycleWithNoRoot_ReturnsRowsInsteadOfEmpty()
    {
        // Arrange
        var rows = new[] { (2L, 3L, "SCAN Orders"), (3L, 2L, "SCAN Items") };

        // Act
        var nodes = SqlitePlanParser.Parse(rows);

        // Assert
        var tables = Flatten(nodes).Select(n => n.Table).OrderBy(t => t, StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "Items", "Orders" }, tables);
    }

    [Fact]
    public void Parse_SelfParentedRowWithNoRoot_ReturnsRow()
    {
        // Arrange
        var rows = new[] { (2L, 2L, "SCAN Orders") };

        // Act
        var nodes = SqlitePlanParser.Parse(rows);

        // Assert
        var node = Assert.Single(nodes);
        Assert.Equal("Orders", node.Table);
        Assert.Empty(node.Children);
    }

    private static IEnumerable<PlanNode> Flatten(IEnumerable<PlanNode> nodes) =>
        nodes.SelectMany(n => new[] { n }.Concat(Flatten(n.Children)));
}
