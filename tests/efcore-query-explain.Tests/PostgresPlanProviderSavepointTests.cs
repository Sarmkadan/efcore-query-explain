using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using EfCore.QueryExplain.Providers;

namespace EfCore.QueryExplain.Tests;

public class PostgresPlanProviderSavepointTests
{
    [Fact]
    public async Task ExplainAsync_ExplainFails_SavesThenRollsBackSavepoint()
    {
        // Arrange
        var connection = new RecordingConnection { ExplainFailure = new InvalidOperationException("boom") };
        var transaction = new RecordingTransaction(connection);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1";
        command.Transaction = transaction;
        var provider = new PostgresPlanProvider();

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.ExplainAsync(command));

        // Assert
        Assert.Equal(3, connection.Calls.Count);
        Assert.Equal("Save", connection.Calls[0].Split(':')[0]);
        Assert.Equal("Execute", connection.Calls[1]);
        Assert.Equal("Rollback", connection.Calls[2].Split(':')[0]);
        Assert.Equal(connection.Calls[0].Split(':')[1], connection.Calls[2].Split(':')[1]);
    }

    [Fact]
    public async Task ExplainAsync_ExplainSucceeds_SavesThenReleasesSavepoint()
    {
        // Arrange
        var connection = new RecordingConnection();
        var transaction = new RecordingTransaction(connection);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1";
        command.Transaction = transaction;
        var provider = new PostgresPlanProvider();

        // Act
        await provider.ExplainAsync(command);

        // Assert
        Assert.Equal(3, connection.Calls.Count);
        Assert.Equal("Save", connection.Calls[0].Split(':')[0]);
        Assert.Equal("Execute", connection.Calls[1]);
        Assert.Equal("Release", connection.Calls[2].Split(':')[0]);
        Assert.Equal(connection.Calls[0].Split(':')[1], connection.Calls[2].Split(':')[1]);
    }

    [Fact]
    public async Task ExplainAsync_ExplainCancelled_RollsBackWithNonCancellableToken()
    {
        // Arrange
        var connection = new RecordingConnection { ExplainFailure = new OperationCanceledException() };
        var transaction = new RecordingTransaction(connection);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1";
        command.Transaction = transaction;
        var provider = new PostgresPlanProvider();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.ExplainAsync(command, cts.Token));

        // Assert
        Assert.Equal("Rollback", connection.Calls[^1].Split(':')[0]);
        Assert.False(transaction.LastRollbackToken.CanBeCanceled);
    }

    private sealed class RecordingConnection : DbConnection
    {
        public List<string> Calls { get; } = new();

        public Exception? ExplainFailure { get; init; }

        [AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;

        public override string Database => "fake";

        public override string DataSource => "fake";

        public override string ServerVersion => "0";

        public override ConnectionState State => ConnectionState.Open;

        public override void ChangeDatabase(string databaseName)
        {
        }

        public override void Close()
        {
        }

        public override void Open()
        {
        }

        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) =>
            throw new NotSupportedException();

        protected override DbCommand CreateDbCommand() => new RecordingCommand(this);
    }

    private sealed class RecordingTransaction : DbTransaction
    {
        private readonly RecordingConnection _connection;

        public RecordingTransaction(RecordingConnection connection)
        {
            _connection = connection;
        }

        public CancellationToken LastRollbackToken { get; private set; }

        protected override DbConnection? DbConnection => _connection;

        public override IsolationLevel IsolationLevel => IsolationLevel.ReadCommitted;

        public override Task SaveAsync(string savepointName, CancellationToken cancellationToken = default)
        {
            _connection.Calls.Add("Save:" + savepointName);
            return Task.CompletedTask;
        }

        public override Task RollbackAsync(string savepointName, CancellationToken cancellationToken = default)
        {
            LastRollbackToken = cancellationToken;
            _connection.Calls.Add("Rollback:" + savepointName);
            return Task.CompletedTask;
        }

        public override Task ReleaseAsync(string savepointName, CancellationToken cancellationToken = default)
        {
            _connection.Calls.Add("Release:" + savepointName);
            return Task.CompletedTask;
        }

        public override void Commit()
        {
        }

        public override void Rollback()
        {
        }
    }

    private sealed class RecordingCommand : DbCommand
    {
        private readonly RecordingConnection _connection;
        private readonly EmptyParameterCollection _parameters = new();

        public RecordingCommand(RecordingConnection connection)
        {
            _connection = connection;
        }

        [AllowNull]
        public override string CommandText { get; set; } = string.Empty;

        public override int CommandTimeout { get; set; }

        public override CommandType CommandType { get; set; } = CommandType.Text;

        public override bool DesignTimeVisible { get; set; }

        public override UpdateRowSource UpdatedRowSource { get; set; }

        protected override DbConnection? DbConnection
        {
            get => _connection;
            set
            {
            }
        }

        protected override DbParameterCollection DbParameterCollection => _parameters;

        protected override DbTransaction? DbTransaction { get; set; }

        public override void Cancel()
        {
        }

        public override int ExecuteNonQuery() => throw new NotSupportedException();

        public override object? ExecuteScalar() => throw new NotSupportedException();

        public override void Prepare()
        {
        }

        protected override DbParameter CreateDbParameter() => throw new NotSupportedException();

        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) =>
            throw new NotSupportedException();

        public override Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public override Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken)
        {
            _connection.Calls.Add("Execute");
            if (_connection.ExplainFailure is { } failure)
            {
                return Task.FromException<object?>(failure);
            }

            return Task.FromResult<object?>("[]");
        }
    }

    private sealed class EmptyParameterCollection : DbParameterCollection
    {
        public override int Count => 0;

        public override object SyncRoot => this;

        public override int Add(object value) => throw new NotSupportedException();

        public override void AddRange(Array values) => throw new NotSupportedException();

        public override void Clear() => throw new NotSupportedException();

        public override bool Contains(object value) => false;

        public override bool Contains(string value) => false;

        public override void CopyTo(Array array, int index)
        {
        }

        public override IEnumerator GetEnumerator() => Array.Empty<object>().GetEnumerator();

        public override int IndexOf(object value) => -1;

        public override int IndexOf(string parameterName) => -1;

        public override void Insert(int index, object value) => throw new NotSupportedException();

        public override void Remove(object value) => throw new NotSupportedException();

        public override void RemoveAt(int index) => throw new NotSupportedException();

        public override void RemoveAt(string parameterName) => throw new NotSupportedException();

        protected override DbParameter GetParameter(int index) => throw new ArgumentOutOfRangeException(nameof(index));

        protected override DbParameter GetParameter(string parameterName) =>
            throw new ArgumentOutOfRangeException(nameof(parameterName));

        protected override void SetParameter(int index, DbParameter value) =>
            throw new ArgumentOutOfRangeException(nameof(index));

        protected override void SetParameter(string parameterName, DbParameter value) =>
            throw new ArgumentOutOfRangeException(nameof(parameterName));
    }
}
