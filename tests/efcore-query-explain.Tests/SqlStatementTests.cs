namespace EfCore.QueryExplain.Tests;

public class SqlStatementTests
{
    [Fact]
    public void IsReadQuery_WithCte_ReturnsTrue()
    {
        Assert.True(SqlStatement.IsReadQuery("WITH c AS (SELECT 1 AS x) SELECT x FROM c"));
    }

    [Fact]
    public void IsReadQuery_BlockCommentBeforeSelect_ReturnsTrue()
    {
        Assert.True(SqlStatement.IsReadQuery("/* report */ SELECT 1"));
    }

    [Fact]
    public void IsReadQuery_LineCommentBeforeSelect_ReturnsTrue()
    {
        Assert.True(SqlStatement.IsReadQuery("-- tag\n  SELECT 1"));
    }

    [Fact]
    public void IsReadQuery_InsertAfterLineComment_ReturnsFalse()
    {
        Assert.False(SqlStatement.IsReadQuery("-- tag\nINSERT INTO t VALUES (1)"));
    }

    [Fact]
    public void IsReadQuery_KeywordPrefixOfIdentifier_ReturnsFalse()
    {
        Assert.False(SqlStatement.IsReadQuery("SELECTED_ROWS"));
    }

    [Fact]
    public void IsReadQuery_UnterminatedBlockComment_ReturnsFalse()
    {
        Assert.False(SqlStatement.IsReadQuery("/* SELECT 1"));
    }

    [Fact]
    public void IsReadQuery_Null_ReturnsFalse()
    {
        Assert.False(SqlStatement.IsReadQuery(null));
    }
}
