using System.Text.RegularExpressions;

namespace EfCore.QueryExplain.Tests;

public class IndexSuggestionBuilderTests
{
    private const string NpgsqlProvider = "Npgsql.EntityFrameworkCore.PostgreSQL";
    private const string SqlServerProvider = "Microsoft.EntityFrameworkCore.SqlServer";

    [Theory]
    [InlineData(
        """"SELECT o."Id", o."Total" FROM "Orders" AS o WHERE o."CustomerId" = @__customerId_0 ORDER BY o."Id"""",
        """CREATE INDEX "IX_Orders_CustomerId" ON "Orders" ("CustomerId");""")]
    [InlineData(
        """SELECT o."Id", o."Total" FROM "Orders" AS o WHERE o."CustomerId" = @p0 AND o."Status" = @p1""",
        """CREATE INDEX "IX_Orders_CustomerId_Status" ON "Orders" ("CustomerId", "Status");""")]
    [InlineData(
        """SELECT o."Id" FROM "Orders" AS o WHERE o."CustomerId" = @p0 OR o."CustomerId" = @p1""",
        """CREATE INDEX "IX_Orders_CustomerId" ON "Orders" ("CustomerId");""")]
    public void Build_NpgsqlWhereColumns_ReturnsExpectedStatement(string commandText, string expected)
    {
        // Arrange
        const string table = "Orders";

        // Act
        var statement = IndexSuggestionBuilder.Build(commandText, table);

        // Assert
        Assert.Equal(expected, statement);
    }

    [Theory]
    [InlineData("""SELECT o."Id" FROM "Orders" AS o WHERE o."Status" = @p0""")]
    [InlineData("""SELECT o."Id" FROM "Orders" AS o WHERE o."Status" IN (@p0, @p1)""")]
    [InlineData("""SELECT o."Id" FROM "Orders" AS o WHERE o."Status" LIKE @p0""")]
    [InlineData("""SELECT o."Id" FROM "Orders" AS o WHERE o."Status" IS NULL""")]
    [InlineData("""SELECT o."Id" FROM "Orders" AS o WHERE o."Status" IS NOT NULL""")]
    [InlineData("""SELECT o."Id" FROM "Orders" AS o WHERE o."Status" BETWEEN @p0 AND @p1""")]
    public void Build_PredicateOperator_IncludesColumn(string commandText)
    {
        // Arrange
        const string table = "Orders";

        // Act
        var statement = IndexSuggestionBuilder.Build(commandText, table);

        // Assert
        Assert.Equal("""CREATE INDEX "IX_Orders_Status" ON "Orders" ("Status");""", statement);
    }

    [Fact]
    public void Build_SqlServerProvider_UsesBracketQuoting()
    {
        // Arrange
        const string commandText = """SELECT [o].[Id] FROM [Orders] AS [o] WHERE [o].[CustomerId] = @p0""";

        // Act
        var statement = IndexSuggestionBuilder.Build(commandText, "Orders", SqlServerProvider);

        // Assert
        Assert.Equal("CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);", statement);
    }

    [Fact]
    public void Build_NonSqlServerProvider_UsesDoubleQuoteQuoting()
    {
        // Arrange
        const string commandText = """SELECT o."Id" FROM "Orders" AS o WHERE o."CustomerId" = @p0""";

        // Act
        var statement = IndexSuggestionBuilder.Build(commandText, "Orders", NpgsqlProvider);

        // Assert
        Assert.Equal("""CREATE INDEX "IX_Orders_CustomerId" ON "Orders" ("CustomerId");""", statement);
    }

    [Fact]
    public void Build_ColumnReferencedTwice_IncludesColumnOnce()
    {
        // Arrange
        const string commandText = """SELECT o."Id" FROM "Orders" AS o WHERE o."CustomerId" > @p0 AND o."CustomerId" < @p1""";

        // Act
        var statement = IndexSuggestionBuilder.Build(commandText, "Orders");

        // Assert
        Assert.Equal("""CREATE INDEX "IX_Orders_CustomerId" ON "Orders" ("CustomerId");""", statement);
    }

    [Theory]
    [InlineData(""""SELECT o."Id" FROM "Orders" AS o ORDER BY o."CustomerId"""")]
    [InlineData("""SELECT o."Id" FROM "Orders" AS o""")]
    public void Build_NoWhereClause_ReturnsNull(string commandText)
    {
        // Arrange
        const string table = "Orders";

        // Act
        var statement = IndexSuggestionBuilder.Build(commandText, table);

        // Assert
        Assert.Null(statement);
    }

    [Fact]
    public void Build_ColumnOnlyInOrderBy_ExcludesColumn()
    {
        // Arrange
        const string commandText = """"SELECT o."Id" FROM "Orders" AS o WHERE o."Status" = @p0 ORDER BY o."CustomerId"""";

        // Act
        var statement = IndexSuggestionBuilder.Build(commandText, "Orders");

        // Assert
        Assert.Equal("""CREATE INDEX "IX_Orders_Status" ON "Orders" ("Status");""", statement);
    }

    [Fact]
    public void Build_TableWithSpaces_CleansIndexNameAndKeepsTableQuoted()
    {
        // Arrange
        const string commandText = """SELECT o."Id" FROM "Order Lines" AS o WHERE o."Customer-Id" = @p0""";

        // Act
        var statement = IndexSuggestionBuilder.Build(commandText, "Order Lines", NpgsqlProvider);

        // Assert
        Assert.Equal("""CREATE INDEX "IX_Order_Lines_Customer_Id" ON "Order Lines" ("Customer-Id");""", statement);
    }

    [Fact]
    public void Build_ReservedWordColumn_QuotesIndexName()
    {
        // Arrange
        const string commandText = """SELECT o."Id" FROM "Orders" AS o WHERE o."Order" = @p0""";

        // Act
        var statement = IndexSuggestionBuilder.Build(commandText, "Orders", NpgsqlProvider);

        // Assert
        Assert.Equal("""CREATE INDEX "IX_Orders_Order" ON "Orders" ("Order");""", statement);
    }

    [Fact]
    public void Build_SqlServerTableWithDash_CleansIndexNameAndBracketsIt()
    {
        // Arrange
        const string commandText = """SELECT [o].[Id] FROM [order-lines] AS [o] WHERE [o].[Customer Id] = @p0""";

        // Act
        var statement = IndexSuggestionBuilder.Build(commandText, "order-lines", SqlServerProvider);

        // Assert
        Assert.Equal("CREATE INDEX [IX_order_lines_Customer_Id] ON [order-lines] ([Customer Id]);", statement);
    }

    [Fact]
    public void Build_LongIndexName_TruncatesToIdentifierLimitWithHashSuffix()
    {
        // Arrange
        const string commandText = """SELECT o."Id" FROM "Orders" AS o WHERE o."FirstVeryLongColumnNameForFiltering" = @p0 AND o."SecondVeryLongColumnNameForFiltering" = @p1""";

        // Act
        var statement = IndexSuggestionBuilder.Build(commandText, "Orders", NpgsqlProvider);

        // Assert
        var name = Assert.Single(Regex.Matches(statement!, "\"(IX_[^\"]+)\"")).Groups[1].Value;
        Assert.Equal(63, name.Length);
        Assert.Matches("^IX_Orders_FirstVeryLongColumnNameForFiltering_SecondVe_[0-9a-f]{8}$", name);
    }

    [Fact]
    public void Build_LongIndexNamesSharingPrefix_ProducesDistinctNames()
    {
        // Arrange
        const string first = """SELECT o."Id" FROM "Orders" AS o WHERE o."FirstVeryLongColumnNameForFiltering" = @p0 AND o."SecondVeryLongColumnNameAlpha" = @p1""";
        const string second = """SELECT o."Id" FROM "Orders" AS o WHERE o."FirstVeryLongColumnNameForFiltering" = @p0 AND o."SecondVeryLongColumnNameBravo" = @p1""";

        // Act
        var firstStatement = IndexSuggestionBuilder.Build(first, "Orders", NpgsqlProvider);
        var secondStatement = IndexSuggestionBuilder.Build(second, "Orders", NpgsqlProvider);

        // Assert
        Assert.NotEqual(firstStatement, secondStatement);
    }

    [Fact]
    public void Build_SchemaQualifiedPostgresTable_IndexesQualifiedTable()
    {
        // Arrange
        const string commandText = """SELECT s."Id" FROM "sales"."Orders" AS s WHERE s."CustomerId" = @p0""";

        // Act
        var statement = IndexSuggestionBuilder.Build(commandText, "Orders", "sales", NpgsqlProvider);

        // Assert
        Assert.Equal("""CREATE INDEX "IX_Orders_CustomerId" ON "sales"."Orders" ("CustomerId");""", statement);
    }

    [Fact]
    public void Build_SchemaQualifiedSqlServerTable_IndexesBracketedQualifiedTable()
    {
        // Arrange
        const string commandText = """SELECT [s].[Id] FROM [sales].[Orders] AS [s] WHERE [s].[CustomerId] = @p0""";

        // Act
        var statement = IndexSuggestionBuilder.Build(commandText, "Orders", "sales", SqlServerProvider);

        // Assert
        Assert.Equal("CREATE INDEX [IX_Orders_CustomerId] ON [sales].[Orders] ([CustomerId]);", statement);
    }

    [Fact]
    public void Build_SchemaQualifiedTableWithoutAlias_IncludesQualifiedPredicate()
    {
        // Arrange
        const string commandText = """SELECT "Id" FROM "sales"."Orders" WHERE "sales"."Orders"."Status" = @p0""";

        // Act
        var statement = IndexSuggestionBuilder.Build(commandText, "Orders", "sales", NpgsqlProvider);

        // Assert
        Assert.Equal("""CREATE INDEX "IX_Orders_Status" ON "sales"."Orders" ("Status");""", statement);
    }

    [Fact]
    public void Build_AliasOfOtherSchemaTable_ExcludesPredicate()
    {
        // Arrange
        const string commandText = """SELECT o."Id" FROM "public"."Orders" AS o WHERE o."Status" = @p0""";

        // Act
        var statement = IndexSuggestionBuilder.Build(commandText, "Orders", "sales", NpgsqlProvider);

        // Assert
        Assert.Null(statement);
    }

    [Fact]
    public void Build_UnqualifiedFromWithSchema_IncludesPredicate()
    {
        // Arrange
        const string commandText = """SELECT o."Id" FROM "Orders" AS o WHERE o."Status" = @p0""";

        // Act
        var statement = IndexSuggestionBuilder.Build(commandText, "Orders", "public", NpgsqlProvider);

        // Assert
        Assert.Equal("""CREATE INDEX "IX_Orders_Status" ON "public"."Orders" ("Status");""", statement);
    }

    [Theory]
    [InlineData("""SELECT o."Id" FROM "Orders" AS o WHERE o."DeletedAt" IS NULL""", """CREATE INDEX "IX_Orders_DeletedAt" ON "Orders" ("DeletedAt");""")]
    [InlineData("""SELECT o."Id" FROM "Orders" AS o WHERE o."DeletedAt" IS NOT NULL""", """CREATE INDEX "IX_Orders_DeletedAt" ON "Orders" ("DeletedAt");""")]
    public void Build_IsNullPredicate_IncludesColumn(string commandText, string expected)
    {
        // Arrange
        const string table = "Orders";

        // Act
        var statement = IndexSuggestionBuilder.Build(commandText, table);

        // Assert
        Assert.Equal(expected, statement);
    }

    [Fact]
    public void Build_BetweenPredicateFollowedByAnotherPredicate_IncludesBothColumns()
    {
        // Arrange
        const string commandText = """SELECT o."Id" FROM "Orders" AS o WHERE o."Total" BETWEEN @p0 AND @p1 AND o."CustomerId" = @p2""";

        // Act
        var statement = IndexSuggestionBuilder.Build(commandText, "Orders");

        // Assert
        Assert.Equal("""CREATE INDEX "IX_Orders_Total_CustomerId" ON "Orders" ("Total", "CustomerId");""", statement);
    }
}
