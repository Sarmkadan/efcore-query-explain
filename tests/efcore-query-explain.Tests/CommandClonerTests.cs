using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using EfCore.QueryExplain.Providers;
using Microsoft.Data.Sqlite;

namespace EfCore.QueryExplain.Tests;

public class CommandClonerTests
{
    [Theory]
    [InlineData(ParameterDirection.Input)]
    [InlineData(ParameterDirection.Output)]
    [InlineData(ParameterDirection.InputOutput)]
    [InlineData(ParameterDirection.ReturnValue)]
    public void CloneWithText_ParameterOfEachDirection_CopiesDirectionAndValue(ParameterDirection direction)
    {
        // Arrange
        // Microsoft.Data.Sqlite only accepts Input, so the fake provider is used for the other directions.
        using var connection = new FakeConnection();
        using var source = connection.CreateCommand();
        source.CommandText = "SELECT @p";
        var parameter = source.CreateParameter();
        parameter.ParameterName = "@p";
        parameter.Value = 42;
        parameter.Direction = direction;
        source.Parameters.Add(parameter);

        // Act
        using var clone = CommandCloner.CloneWithText(source, "EXPLAIN SELECT @p");

        // Assert
        Assert.Equal(direction, clone.Parameters[0].Direction);
        Assert.Equal(42, clone.Parameters[0].Value);
    }

    [Fact]
    public void CloneWithText_ParameterWithDBNullValue_CopiesDBNull()
    {
        // Arrange
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var source = connection.CreateCommand();
        source.CommandText = "SELECT @p";
        source.Parameters.Add(new SqliteParameter("@p", DBNull.Value));

        // Act
        using var clone = CommandCloner.CloneWithText(source, "SELECT @p");

        // Assert
        Assert.Equal(DBNull.Value, clone.Parameters[0].Value);
    }

    [Fact]
    public void CloneWithText_SourceHasTransaction_CarriesTransactionOver()
    {
        // Arrange
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var transaction = connection.BeginTransaction();
        using var source = connection.CreateCommand();
        source.CommandText = "SELECT 1";
        source.Transaction = transaction;

        // Act
        using var clone = CommandCloner.CloneWithText(source, "SELECT 2");

        // Assert
        Assert.Same(transaction, clone.Transaction);
    }

    [Fact]
    public void CloneWithText_ChangeCloneParameterValue_LeavesSourceUnchanged()
    {
        // Arrange
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var source = connection.CreateCommand();
        source.CommandText = "SELECT @p";
        source.Parameters.Add(new SqliteParameter("@p", "original"));
        using var clone = CommandCloner.CloneWithText(source, "SELECT @p");

        // Act
        clone.Parameters[0].Value = "changed";

        // Assert
        Assert.Equal("original", source.Parameters[0].Value);
    }

    [Fact]
    public void CloneWithText_SourceWithoutConnection_ThrowsInvalidOperationException()
    {
        // Arrange
        using var source = new SqliteCommand("SELECT 1");

        // Act
        var ex = Assert.Throws<InvalidOperationException>(() => CommandCloner.CloneWithText(source, "SELECT 2"));

        // Assert
        Assert.Contains("connection", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CloneWithText_SourceHasCommandTimeout_CopiesCommandTimeout()
    {
        // Arrange
        using var connection = new FakeConnection();
        using var source = connection.CreateCommand();
        source.CommandText = "SELECT 1";
        source.CommandTimeout = 120;

        // Act
        using var clone = CommandCloner.CloneWithText(source, "SELECT 2");

        // Assert
        Assert.Equal(120, clone.CommandTimeout);
    }

    [Fact]
    public void CloneWithText_ParameterIsNullable_CopiesIsNullable()
    {
        // Arrange
        using var connection = new FakeConnection();
        using var source = connection.CreateCommand();
        source.CommandText = "SELECT @p";
        var parameter = source.CreateParameter();
        parameter.ParameterName = "@p";
        parameter.IsNullable = true;
        source.Parameters.Add(parameter);

        // Act
        using var clone = CommandCloner.CloneWithText(source, "SELECT @p");

        // Assert
        Assert.True(clone.Parameters[0].IsNullable);
    }

    [Fact]
    public void CloneWithText_ParameterWithPrecisionAndScale_CopiesPrecisionAndScale()
    {
        // Arrange
        using var connection = new FakeConnection();
        using var source = connection.CreateCommand();
        source.CommandText = "SELECT @p";
        var parameter = (FakeParameter)source.CreateParameter();
        parameter.ParameterName = "@p";
        parameter.Precision = 18;
        parameter.Scale = 4;
        source.Parameters.Add(parameter);

        // Act
        using var clone = CommandCloner.CloneWithText(source, "SELECT @p");

        // Assert
        var copy = Assert.IsType<FakeParameter>(clone.Parameters[0]);
        Assert.Equal(18, copy.Precision);
        Assert.Equal(4, copy.Scale);
    }

    private sealed class FakeConnection : DbConnection
    {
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

        protected override DbCommand CreateDbCommand() => new FakeCommand(this);
    }

    private sealed class FakeCommand : DbCommand
    {
        private readonly FakeConnection _connection;
        private readonly FakeParameterCollection _parameters = new();

        public FakeCommand(FakeConnection connection)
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

        protected override DbParameter CreateDbParameter() => new FakeParameter();

        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) =>
            throw new NotSupportedException();
    }

    private sealed class FakeParameter : DbParameter
    {
        public override byte Precision { get; set; }

        public override byte Scale { get; set; }

        public override DbType DbType { get; set; }

        public override ParameterDirection Direction { get; set; }

        public override bool IsNullable { get; set; }

        [AllowNull]
        public override string ParameterName { get; set; } = string.Empty;

        public override int Size { get; set; }

        [AllowNull]
        public override string SourceColumn { get; set; } = string.Empty;

        public override bool SourceColumnNullMapping { get; set; }

        public override DataRowVersion SourceVersion { get; set; }

        public override object? Value { get; set; }

        public override void ResetDbType()
        {
        }
    }

    private sealed class FakeParameterCollection : DbParameterCollection
    {
        private readonly List<DbParameter> _items = new();

        public override int Count => _items.Count;

        public override object SyncRoot => _items;

        public override int Add(object value)
        {
            _items.Add((DbParameter)value);
            return _items.Count - 1;
        }

        public override void AddRange(Array values)
        {
            foreach (var value in values)
            {
                Add(value!);
            }
        }

        public override void Clear() => _items.Clear();

        public override bool Contains(object value) => _items.Contains((DbParameter)value);

        public override bool Contains(string value) => IndexOf(value) >= 0;

        public override void CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);

        public override IEnumerator GetEnumerator() => _items.GetEnumerator();

        public override int IndexOf(object value) => _items.IndexOf((DbParameter)value);

        public override int IndexOf(string parameterName) =>
            _items.FindIndex(p => p.ParameterName == parameterName);

        public override void Insert(int index, object value) => _items.Insert(index, (DbParameter)value);

        public override void Remove(object value) => _items.Remove((DbParameter)value);

        public override void RemoveAt(int index) => _items.RemoveAt(index);

        public override void RemoveAt(string parameterName) => _items.RemoveAt(IndexOf(parameterName));

        protected override DbParameter GetParameter(int index) => _items[index];

        protected override DbParameter GetParameter(string parameterName) => _items[IndexOf(parameterName)];

        protected override void SetParameter(int index, DbParameter value) => _items[index] = value;

        protected override void SetParameter(string parameterName, DbParameter value) =>
            _items[IndexOf(parameterName)] = value;
    }
}
