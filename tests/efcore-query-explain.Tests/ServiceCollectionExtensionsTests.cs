using EfCore.QueryExplain.Providers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EfCore.QueryExplain.Tests;

public class ServiceCollectionExtensionsTests
{
    private static ServiceProvider BuildProvider(Action<QueryExplainOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddQueryExplain(configure);

        return services.BuildServiceProvider();
    }

    [Fact]
    public void AddQueryExplain_ResolveInterceptor_ReturnsInterceptor()
    {
        // Arrange
        using var provider = BuildProvider();

        // Act
        var interceptor = provider.GetRequiredService<QueryExplainInterceptor>();

        // Assert
        Assert.NotNull(interceptor);
    }

    [Fact]
    public void AddQueryExplain_ResolvePlanProviders_ReturnsThreeProviders()
    {
        // Arrange
        using var provider = BuildProvider();

        // Act
        var planProviders = provider.GetServices<IQueryPlanProvider>().ToList();

        // Assert
        Assert.Equal(3, planProviders.Count);
        Assert.Contains(planProviders, p => p is PostgresPlanProvider);
        Assert.Contains(planProviders, p => p is SqlServerPlanProvider);
        Assert.Contains(planProviders, p => p is SqlitePlanProvider);
    }

    [Fact]
    public void AddQueryExplain_ConfigureCallback_AppliesValuesToOptions()
    {
        // Arrange
        using var provider = BuildProvider(o => o.NPlusOneThreshold = 7);

        // Act
        var options = provider.GetRequiredService<IOptions<QueryExplainOptions>>().Value;

        // Assert
        Assert.Equal(7, options.NPlusOneThreshold);
    }

    [Fact]
    public void AddQueryExplain_InvalidOptions_ThrowsOptionsValidationExceptionOnAccess()
    {
        // Arrange
        using var provider = BuildProvider(o => o.NPlusOneThreshold = 1);

        // Act
        var exception = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IOptions<QueryExplainOptions>>().Value);

        // Assert
        Assert.Contains("NPlusOneThreshold must be at least 2", exception.Failures);
    }

    [Fact]
    public void AddQueryExplain_InvalidConfigSection_FailuresContainEachSpecificMessage()
    {
        // Arrange
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["NPlusOneThreshold"] = "1",
                ["ExplainTimeout"] = "00:00:00",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddQueryExplain(configuration);
        using var provider = services.BuildServiceProvider();

        // Act
        var exception = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IOptions<QueryExplainOptions>>().Value);

        // Assert
        Assert.Contains("NPlusOneThreshold must be at least 2", exception.Failures);
        Assert.Contains("ExplainTimeout must be greater than zero", exception.Failures);
        Assert.DoesNotContain("Invalid QueryExplainOptions", exception.Failures);
    }
}
