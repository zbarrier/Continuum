using KurrentDB.Client;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Orleans.Runtime;

namespace Continuum.Streaming.Orleans.KurrentDB.Abstractions.Tests;

/// <summary>
/// Verifies which registered KurrentDB clients count as separate connections. Nothing here connects to a server.
/// </summary>
public class KurrentDBConnectionsTests
{
    private readonly ServiceCollection _services = new();
    private readonly CapturingLogger _logger = new();

    [Fact]
    public void Finds_every_keyed_client_in_registration_order()
    {
        AddClient("shared", "kurrentdb://shared:2113?tls=false");
        AddClient("dedicated", "kurrentdb://dedicated:2113?tls=false");
        _services.AddSingleton(new KurrentDBClient(KurrentDBClientSettings.Create("kurrentdb://unnamed:2113?tls=false")));

        Assert.Equal(["shared", "dedicated"], Create().All);
        Assert.DoesNotContain(_logger.Entries, entry => entry.Level == LogLevel.Warning);
    }

    [Theory]
    [InlineData("kurrentdb://node1:2113?tls=false", "kurrentdb://node1:2113?tls=false")]
    [InlineData("kurrentdb://node1:2113?tls=false", "kurrentdb://admin:changeit@NODE1:2113?tls=false&connectionName=other")]
    [InlineData("kurrentdb://node1:2113,node2:2113,node3:2113?tls=false", "kurrentdb://node3:2113,node4:2113?tls=false")]
    [InlineData("kurrentdb://node1:2113,node2:2113?tls=false", "kurrentdb://node2:2113?tls=false")]
    [InlineData("kurrentdb+discover://node1:2113?tls=false", "kurrentdb://node1:2113?tls=false")]
    public void Ignores_a_connection_to_the_same_database_with_a_warning(string first, string second)
    {
        AddClient("first", first);
        AddClient("second", second);

        Assert.Equal(["first"], Create().All);

        var warning = Assert.Single(_logger.Entries, entry => entry.Level == LogLevel.Warning);
        Assert.Contains("'first'", warning.Message);
        Assert.Contains("'second'", warning.Message);
    }

    [Fact]
    public void Servers_on_different_ports_of_a_host_are_different_connections()
    {
        AddClient("first", "kurrentdb://localhost:2113?tls=false");
        AddClient("second", "kurrentdb://localhost:2114?tls=false");

        Assert.Equal(["first", "second"], Create().All);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(new object[] { new string[0] })]
    public void Selects_every_connection_without_names(string[]? connectionNames)
    {
        AddClient("shared", "kurrentdb://shared:2113?tls=false");
        AddClient("dedicated", "kurrentdb://dedicated:2113?tls=false");

        Assert.Equal(["shared", "dedicated"], Create().Select(connectionNames));
    }

    // Only the selected names are compared, so the second name of a database can be the one that is used.
    [Fact]
    public void Selects_the_named_connections()
    {
        AddClient("first", "kurrentdb://node1:2113?tls=false");
        AddClient("second", "kurrentdb://node1:2113?tls=false");
        AddClient("third", "kurrentdb://node2:2113?tls=false");

        Assert.Equal(["second"], Create().Select(["second", "second"]));
        Assert.DoesNotContain(_logger.Entries, entry => entry.Level == LogLevel.Warning);
    }

    [Fact]
    public void Rejects_a_name_that_is_not_registered()
    {
        AddClient("shared", "kurrentdb://shared:2113?tls=false");

        var exception = Assert.Throws<OrleansConfigurationException>(() => Create().Select(["shared", "missing"]));

        Assert.Contains("'missing'", exception.Message);
    }

    [Fact]
    public void Rejects_an_application_without_connections()
    {
        Assert.Throws<OrleansConfigurationException>(() => Create().Select(null));
    }

    private void AddClient(string connectionName, string connectionString)
        => _services.AddKeyedSingleton(connectionName, (_, _) => new KurrentDBClient(KurrentDBClientSettings.Create(connectionString)));

    private KurrentDBConnections Create() => new(_services, _services.BuildServiceProvider(), _logger);

    private sealed class CapturingLogger : ILogger<KurrentDBConnections>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }
}
