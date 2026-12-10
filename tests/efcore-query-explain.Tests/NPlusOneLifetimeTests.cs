using System.Runtime.CompilerServices;
using EfCore.QueryExplain.Providers;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ShopContext = EfCore.QueryExplain.Tests.QueryExplainInterceptorTests.ShopContext;

namespace EfCore.QueryExplain.Tests;

public class NPlusOneLifetimeTests
{
    [Fact]
    public void Record_ManyDistinctContexts_ReleasesStateOnceContextsAreCollected()
    {
        // Arrange
        using var connection = OpenConnection();
        var detector = new NPlusOneDetector();
        var interceptor = CreateInterceptor(detector, threshold: 3);
        RunOneQueryPerContext(connection, interceptor, contextCount: 100);

        // Act
        for (var i = 0; i < 5 && detector.TrackedContextCount > 0; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        // Assert
        Assert.Equal(0, detector.TrackedContextCount);
    }

    [Fact]
    public void ToList_PooledContextNewLease_StartsCountingFromZero()
    {
        // Arrange
        using var connection = OpenConnection();
        var interceptor = CreateInterceptor(new NPlusOneDetector(), threshold: 3);
        var services = new ServiceCollection();
        services.AddDbContextPool<ShopContext>(o => o.UseSqlite(connection).UseQueryExplain(interceptor));
        using var provider = services.BuildServiceProvider();
        var findings = new List<QueryFinding>();
        interceptor.FindingReported += (_, finding) => findings.Add(finding);

        // Act
        var (firstInstance, firstLease) = RunLeaseQueries(provider);
        var (secondInstance, secondLease) = RunLeaseQueries(provider);

        // Assert
        Assert.Equal(firstInstance, secondInstance);
        Assert.NotEqual(firstLease, secondLease);
        Assert.DoesNotContain(findings, f => f.Kind == FindingKind.NPlusOne);
    }

    /// <summary>
    /// Leases the pooled context in its own scope, runs two identical queries and returns the context identity.
    /// Disposing the scope returns the context to the pool.
    /// </summary>
    private static (Guid InstanceId, int Lease) RunLeaseQueries(ServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ShopContext>();
        ctx.Database.EnsureCreated();
        _ = ctx.Customers.Count();
        _ = ctx.Customers.Count();
        return (ctx.ContextId.InstanceId, ctx.ContextId.Lease);
    }

    /// <summary>
    /// Creates and disposes contexts in a separate frame so that nothing from the caller keeps them alive.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunOneQueryPerContext(SqliteConnection connection, QueryExplainInterceptor interceptor, int contextCount)
    {
        for (var i = 0; i < contextCount; i++)
        {
            using var ctx = CreateContext(connection, interceptor);
            _ = ctx.Customers.Count();
        }
    }

    private static QueryExplainInterceptor CreateInterceptor(NPlusOneDetector detector, int threshold)
    {
        var options = new QueryExplainOptions { NPlusOneThreshold = threshold };

        return new QueryExplainInterceptor(
            options,
            [new SqlitePlanProvider()],
            [new SequentialScanAnalyzer()],
            detector,
            NullLogger<QueryExplainInterceptor>.Instance);
    }

    private static SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        return connection;
    }

    private static ShopContext CreateContext(SqliteConnection connection, QueryExplainInterceptor interceptor)
    {
        var options = new DbContextOptionsBuilder()
            .UseSqlite(connection)
            .UseQueryExplain(interceptor)
            .Options;

        var ctx = new ShopContext(options);
        ctx.Database.EnsureCreated();
        return ctx;
    }
}
