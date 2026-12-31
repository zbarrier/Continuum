using System.Net;
using System.Runtime.CompilerServices;

using KurrentDB.Client;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Orleans.Runtime;

namespace Continuum.Streaming.Orleans.KurrentDB;

/// <summary>
///     Finds the KurrentDB connections of the application, so a subscription registered once can run on each of them. A
///     connection is a <see cref="KurrentDBClient" /> registered as a keyed service; its key is the connection name.
/// </summary>
/// <remarks>
///     Names whose clients point at the same KurrentDB node or cluster are one connection. The first one registered is
///     used and the others are ignored with a warning, since reading a database twice would handle its events twice. Two
///     different host names for the same server are not recognized as the same.
/// </remarks>
public sealed class KurrentDBConnections
{
    private readonly IServiceCollection _services;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<KurrentDBConnections> _logger;
    private readonly Lazy<IReadOnlyList<string>> _all;

    /// <summary>
    ///     Initializes a new instance of the <see cref="KurrentDBConnections" /> class.
    /// </summary>
    /// <param name="services">The service collection the clients are registered in. It is read on first use, so clients may be registered after this.</param>
    /// <param name="serviceProvider">The service provider the clients are resolved from.</param>
    /// <param name="logger">The logger.</param>
    public KurrentDBConnections(IServiceCollection services, IServiceProvider serviceProvider, ILogger<KurrentDBConnections> logger)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(serviceProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _services = services;
        _serviceProvider = serviceProvider;
        _logger = logger;
        _all = new Lazy<IReadOnlyList<string>>(() => SkipDuplicates(GetRegisteredNames()));
    }

    /// <summary>
    ///     The names of every registered connection, in registration order and without duplicates.
    /// </summary>
    public IReadOnlyList<string> All => _all.Value;

    /// <summary>
    ///     Selects the connections to read from.
    /// </summary>
    /// <param name="connectionNames">The names to select, or <see langword="null" /> or empty for every registered connection.</param>
    /// <returns>The connection names, without duplicates.</returns>
    /// <exception cref="OrleansConfigurationException">Thrown when a name is not registered, or when there is no connection at all.</exception>
    public IReadOnlyList<string> Select(IReadOnlyCollection<string>? connectionNames)
    {
        if (connectionNames is null || connectionNames.Count == 0)
        {
            return All.Count > 0
                ? All
                : throw new OrleansConfigurationException($"No KurrentDB connection was found. Register a {nameof(KurrentDBClient)} as a keyed singleton, with the connection name as its key.");
        }

        var registered = GetRegisteredNames();
        foreach (var connectionName in connectionNames)
        {
            if (!registered.Contains(connectionName, StringComparer.Ordinal))
            {
                throw new OrleansConfigurationException($"The KurrentDB connection '{connectionName}' is not registered. Registered connections: {(registered.Count > 0 ? string.Join(", ", registered) : "none")}.");
            }
        }
        return SkipDuplicates(connectionNames.Distinct(StringComparer.Ordinal));
    }

    private List<string> GetRegisteredNames()
        => _services
            .Where(service => service.IsKeyedService && service.ServiceType == typeof(KurrentDBClient))
            .Select(service => service.ServiceKey)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();

    private List<string> SkipDuplicates(IEnumerable<string> connectionNames)
    {
        var selected = new List<string>();
        var connectionsByAddress = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var connectionName in connectionNames)
        {
            var addresses = GetAddresses(_serviceProvider.GetRequiredKeyedService<KurrentDBClient>(connectionName));
            // Any shared node means the same cluster, even when the connections list different nodes of it.
            var duplicateOf = addresses.Select(connectionsByAddress.GetValueOrDefault).FirstOrDefault(name => name is not null);
            foreach (var address in addresses)
            {
                connectionsByAddress.TryAdd(address, duplicateOf ?? connectionName);
            }
            if (duplicateOf is not null)
            {
                _logger.DuplicateConnectionIgnored(connectionName, duplicateOf, string.Join(", ", addresses));
                continue;
            }
            _logger.ConnectionFound(connectionName, string.Join(", ", addresses));
            selected.Add(connectionName);
        }
        return selected;
    }

    internal static IReadOnlyList<string> GetAddresses(KurrentDBClient client)
    {
        var connectivity = GetSettings(client).ConnectivitySettings;
        if (connectivity.GossipSeeds is { Length: > 0 } gossipSeeds)
        {
            return gossipSeeds.Select(FormatEndPoint).ToList();
        }
        return connectivity.Address is { } address ? [$"{address.Host}:{address.Port}"] : [];
    }

    private static string FormatEndPoint(EndPoint endPoint) => endPoint switch
    {
        DnsEndPoint dns => $"{dns.Host}:{dns.Port}",
        IPEndPoint ip => ip.ToString(),
        _ => endPoint.ToString() ?? string.Empty
    };

    // The client does not expose the address it connects to.
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_Settings")]
    private static extern KurrentDBClientSettings GetSettings(KurrentDBClientBase client);
}

internal static partial class KurrentDBConnectionsLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Found KurrentDB connection '{ConnectionName}' at {Address}.")]
    public static partial void ConnectionFound(this ILogger logger, string connectionName, string address);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignoring KurrentDB connection '{ConnectionName}' because it points at the same database as connection '{DuplicateOf}' ({Address}).")]
    public static partial void DuplicateConnectionIgnored(this ILogger logger, string connectionName, string duplicateOf, string address);
}
