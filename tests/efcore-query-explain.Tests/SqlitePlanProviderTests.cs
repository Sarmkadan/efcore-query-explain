using System.Data;
using EfCore.QueryExplain.Providers;
using Microsoft.Data.Sqlite;

namespace EfCore.QueryExplain.Tests;

public class SqlitePlanProviderTests
{
    [Fact]
    public async Task ExplainAsync_ParameterizedQueryWithoutIndex_ReturnsScanOnOrders()
    {
        // Arrange
        using var database = new SharedMemoryDatabase();
        using var connection = database.OpenConnection();
        using var command = CreateOrdersCommand(connection);
        var provider = new SqlitePlanProvider();

        // Act
        var plan = await provider.ExplainAsync(command);

        // Assert
        Assert.NotNull(plan);
        Assert.Contains(plan.Flatten(), node => node.Operation == "SCAN" && node.Table == "Orders");
    }

    [Fact]
    public async Task ExplainAsync_ParameterizedQueryAfterCreateIndex_ReturnsSearchUsingIndex()
    {
        // Arrange
        using var database = new SharedMemoryDatabase();
        using var connection = database.OpenConnection();
        using var command = CreateOrdersCommand(connection);
        ExecuteNonQuery(connection, "CREATE INDEX IX_Orders_CustomerId ON Orders (CustomerId)");
        var provider = new SqlitePlanProvider();

        // Act
        var plan = await provider.ExplainAsync(command);

        // Assert
        Assert.NotNull(plan);
        Assert.Contains(
            plan.Flatten(),
            node => node.Operation == "SEARCH" && node.Table == "Orders" && node.Index == "IX_Orders_CustomerId");
    }

    [Fact]
    public async Task ExplainAsync_ClosedConnection_OpensAndClosesConnection()
    {
        // Arrange
        using var database = new SharedMemoryDatabase();
        using var connection = database.CreateConnection();
        using var command = CreateOrdersCommand(connection);
        var provider = new SqlitePlanProvider();

        // Act
        var plan = await provider.ExplainAsync(command);

        // Assert
        Assert.NotNull(plan);
        Assert.Equal(ConnectionState.Closed, connection.State);
    }

    [Fact]
    public async Task ExplainAsync_OpenConnection_LeavesConnectionOpen()
    {
        // Arrange
        using var database = new SharedMemoryDatabase();
        using var connection = database.OpenConnection();
        using var command = CreateOrdersCommand(connection);
        var provider = new SqlitePlanProvider();

        // Act
        await provider.ExplainAsync(command);

        // Assert
        Assert.Equal(ConnectionState.Open, connection.State);
    }

    [Fact]
    public async Task ExplainAsync_NonSelectCommand_ReturnsNull()
    {
        // Arrange
        using var database = new SharedMemoryDatabase();
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Orders WHERE CustomerId = 1";
        var provider = new SqlitePlanProvider();

        // Act
        var plan = await provider.ExplainAsync(command);

        // Assert
        Assert.Null(plan);
    }

    [Fact]
    public async Task ExplainAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        // Arrange
        using var database = new SharedMemoryDatabase();
        using var connection = database.CreateConnection();
        using var command = CreateOrdersCommand(connection);
        var provider = new SqlitePlanProvider();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act & Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.ExplainAsync(command, cts.Token));
        Assert.Equal(ConnectionState.Closed, connection.State);
    }

    [Fact]
    public async Task ExplainAsync_OpenTransaction_ReturnsPlanAndKeepsTransactionUsable()
    {
        // Arrange
        using var database = new SharedMemoryDatabase();
        using var connection = database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var command = CreateOrdersCommand(connection);
        command.Transaction = transaction;
        var provider = new SqlitePlanProvider();

        // Act
        var plan = await provider.ExplainAsync(command);
        transaction.Commit();

        // Assert
        Assert.NotNull(plan);
        Assert.Equal(ConnectionState.Open, connection.State);
    }

    private static SqliteCommand CreateOrdersCommand(SqliteConnection connection)
    {
        var command = connection.CreateCommand();
        command.CommandText = "SELECT Id FROM Orders WHERE CustomerId = @p";
        command.Parameters.AddWithValue("@p", 42);
        return command;
    }

    private static void ExecuteNonQuery(SqliteConnection connection, string commandText)
    {
        using var command = connection.CreateCommand();
        command.CommandText = commandText;
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// A named shared-cache in-memory database. A keep-alive connection holds it open so that
    /// connections opened and closed by the provider do not discard the schema.
    /// </summary>
    private sealed class SharedMemoryDatabase : IDisposable
    {
        private readonly string _connectionString =
            $"Data Source=SqlitePlanProviderTests-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";

        private readonly SqliteConnection _keepAlive;

        public SharedMemoryDatabase()
        {
            _keepAlive = new SqliteConnection(_connectionString);
            _keepAlive.Open();
            ExecuteNonQuery(_keepAlive, "CREATE TABLE Orders (Id INTEGER PRIMARY KEY, CustomerId INTEGER NOT NULL)");
        }

        public SqliteConnection CreateConnection() => new(_connectionString);

        public SqliteConnection OpenConnection()
        {
            var connection = CreateConnection();
            connection.Open();
            return connection;
        }

        public void Dispose() => _keepAlive.Dispose();
    }
}
