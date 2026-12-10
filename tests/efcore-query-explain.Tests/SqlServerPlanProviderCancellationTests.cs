using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using EfCore.QueryExplain.Providers;

namespace EfCore.QueryExplain.Tests;

public class SqlServerPlanProviderCancellationTests
{
    [Fact]
    public async Task ExplainAsync_CancelledDuringPlanQuery_RunsShowPlanXmlOff()
    {
        // Arrange
        var connection = new RecordingConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1";
        var provider = new SqlServerPlanProvider();
        using var cts = new CancellationTokenSource();

        // Act
        var explain = provider.ExplainAsync(command, cts.Token);
        await connection.PlanQueryStarted.Task;
        cts.Cancel();

        // Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => explain);
        Assert.Contains("SET SHOWPLAN_XML ON", connection.ExecutedCommands);
        Assert.Contains("SET SHOWPLAN_XML OFF", connection.ExecutedCommands);
    }

    private sealed class RecordingConnection : DbConnection
    {
        public List<string> ExecutedCommands { get; } = new();

        public TaskCompletionSource PlanQueryStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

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

        public override Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _connection.ExecutedCommands.Add(CommandText);
            return Task.FromResult(0);
        }

        public override async Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken)
        {
            _connection.ExecutedCommands.Add(CommandText);
            _connection.PlanQueryStarted.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return null;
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
