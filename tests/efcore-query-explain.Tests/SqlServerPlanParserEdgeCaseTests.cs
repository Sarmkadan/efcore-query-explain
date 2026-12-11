using System.Globalization;
using EfCore.QueryExplain.Providers;

namespace EfCore.QueryExplain.Tests;

public class SqlServerPlanParserEdgeCaseTests
{
    [Fact]
    public void Parse_MultipleStatements_ReturnsRootFromEachQueryPlan()
    {
        // Arrange
        const string xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" Version="1.5" Build="16.0.1000.6">
              <BatchSequence>
                <Batch>
                  <Statements>
                    <StmtSimple StatementText="SELECT 1">
                      <QueryPlan>
                        <RelOp PhysicalOp="Clustered Index Scan" EstimateRows="10" EstimatedTotalSubtreeCost="0.1" />
                      </QueryPlan>
                    </StmtSimple>
                    <StmtSimple StatementText="SELECT 2">
                      <QueryPlan>
                        <RelOp PhysicalOp="Index Seek" EstimateRows="1" EstimatedTotalSubtreeCost="0.2" />
                      </QueryPlan>
                    </StmtSimple>
                  </Statements>
                </Batch>
              </BatchSequence>
            </ShowPlanXML>
            """;

        // Act
        var nodes = SqlServerPlanParser.Parse(xml);

        // Assert
        Assert.Equal(2, nodes.Count);
        Assert.Equal("Clustered Index Scan", nodes[0].Operation);
        Assert.Equal("Index Seek", nodes[1].Operation);
    }

    [Fact]
    public void Parse_ObjectWithDatabaseAndSchema_KeepsOnlyTableName()
    {
        // Arrange
        const string xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" Version="1.5" Build="16.0.1000.6">
              <BatchSequence>
                <Batch>
                  <Statements>
                    <StmtSimple StatementText="SELECT ...">
                      <QueryPlan>
                        <RelOp PhysicalOp="Clustered Index Scan" EstimateRows="5" EstimatedTotalSubtreeCost="0.1">
                          <IndexScan Ordered="true" ScanDirection="FORWARD">
                            <Object Database="[Shop]" Schema="[dbo]" Table="[Order Lines]" Index="[PK_OrderLines]" />
                          </IndexScan>
                        </RelOp>
                      </QueryPlan>
                    </StmtSimple>
                  </Statements>
                </Batch>
              </BatchSequence>
            </ShowPlanXML>
            """;

        // Act
        var root = Assert.Single(SqlServerPlanParser.Parse(xml));

        // Assert
        Assert.Equal("Order Lines", root.Table);
        Assert.Equal("PK_OrderLines", root.Index);
    }

    [Fact]
    public void Parse_ExponentEstimateRowsUnderGermanCulture_ParsesWithInvariantCulture()
    {
        // Arrange
        const string xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" Version="1.5" Build="16.0.1000.6">
              <BatchSequence>
                <Batch>
                  <Statements>
                    <StmtSimple StatementText="SELECT ...">
                      <QueryPlan>
                        <RelOp PhysicalOp="Table Scan" EstimateRows="1.0E+6" EstimatedTotalSubtreeCost="0.1" />
                      </QueryPlan>
                    </StmtSimple>
                  </Statements>
                </Batch>
              </BatchSequence>
            </ShowPlanXML>
            """;
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            // Act
            var root = Assert.Single(SqlServerPlanParser.Parse(xml));

            // Assert
            Assert.Equal(1_000_000L, root.EstimatedRows);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
