using System.Net;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

using KurrentDB.Client;

namespace Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Tests.Integration;

public sealed class KurrentDBFixture : IAsyncLifetime
{
    private const int KurrentDBPort = 2113;

    // Pinned so a new KurrentDB release cannot change test behavior unnoticed.
    // A random host port lets parallel runs and leftover containers coexist.
    private readonly IContainer _container = CreateContainer();
    private readonly IContainer _secondContainer = CreateContainer();

    private static IContainer CreateContainer() => new ContainerBuilder("docker.kurrent.io/kurrent-latest/kurrentdb:26.2.3")
        .WithPortBinding(KurrentDBPort, true)
        .WithEnvironment("KURRENTDB_INSECURE", "true")
        .WithEnvironment("KURRENTDB_MEM_DB", "true")
        .WithWaitStrategy(Wait.ForUnixContainer()
            .UntilHttpRequestIsSucceeded(r => r
                .ForPort(KurrentDBPort)
                .ForPath("/health/live")
                .ForStatusCode(HttpStatusCode.NoContent)
                .ForStatusCode(HttpStatusCode.OK)))
        .Build();

    public string ConnectionString { get; private set; } = default!;

    /// <summary>A second database, for tests of subscriptions that run on several connections.</summary>
    public string SecondConnectionString { get; private set; } = default!;

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_container.StartAsync(), _secondContainer.StartAsync());
        ConnectionString = GetConnectionString(_container);
        SecondConnectionString = GetConnectionString(_secondContainer);
        await Task.WhenAll(WaitUntilReadyAsync(ConnectionString), WaitUntilReadyAsync(SecondConnectionString));
    }

    private static string GetConnectionString(IContainer container) => FormattableString.Invariant(
        $"kurrentdb://{container.Hostname}:{container.GetMappedPublicPort(KurrentDBPort)}?tls=false");

    public async ValueTask DisposeAsync()
    {
        await _container.DisposeAsync();
        await _secondContainer.DisposeAsync();
    }

    // /health/live passes once the process is up, before the node has become leader and accepts writes, so retry a
    // write for a while. Otherwise the first test can fail with "Server Is Not Ready".
    private static async Task WaitUntilReadyAsync(string connectionString)
    {
        await using var client = new KurrentDBClient(KurrentDBClientSettings.Create(connectionString));
        var deadline = DateTime.UtcNow.AddMinutes(1);
        while (true)
        {
            try
            {
                await client.AppendToStreamAsync($"readiness-{Guid.NewGuid():N}", StreamState.NoStream,
                    [new EventData(Uuid.NewUuid(), "readiness", ReadOnlyMemory<byte>.Empty)]);
                return;
            }
            catch (Exception) when (DateTime.UtcNow < deadline)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250));
            }
        }
    }
}

[CollectionDefinition(Name)]
public class KurrentDBCollection : ICollectionFixture<KurrentDBFixture>
{
    public const string Name = "KurrentDBCollection";
}
