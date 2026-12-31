using Orleans.Configuration;
using Orleans.Runtime;

namespace Continuum.Streaming.Orleans.KurrentDB.StreamProvider;

/// <summary>
///     The KurrentDB connections one stream provider uses. Registered as a keyed service per stream provider name.
/// </summary>
internal sealed class KurrentDBStreamConnections
{
    private readonly string _providerName;
    private readonly Lazy<IReadOnlyList<string>> _names;

    public KurrentDBStreamConnections(KurrentDBConnections connections, KurrentDBOptions options, string providerName)
    {
        ArgumentNullException.ThrowIfNull(connections);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerName);
        _providerName = providerName;
        _names = new Lazy<IReadOnlyList<string>>(() => Select(connections, options));
    }

    /// <summary>
    ///     The connection names, in ordinal order.
    /// </summary>
    public IReadOnlyList<string> Names => _names.Value;

    /// <summary>
    ///     The only connection of a stream provider that cannot use more than one.
    /// </summary>
    /// <exception cref="OrleansConfigurationException">The stream provider has several connections.</exception>
    public string Single => Names.Count == 1
        ? Names[0]
        : throw new OrleansConfigurationException($"KurrentDB stream provider {_providerName} uses persistent subscriptions, which run on one connection, but has {Names.Count}: {string.Join(", ", Names)}. Set {nameof(KurrentDBOptions)}.{nameof(KurrentDBOptions.ConnectionNames)} to the one to use.");

    // Orleans numbers the queues in this order, so every silo must have the same order whatever order it registers its
    // connections in.
    private IReadOnlyList<string> Select(KurrentDBConnections connections, KurrentDBOptions options)
    {
        try
        {
            return connections.Select(options.ConnectionNames).Order(StringComparer.Ordinal).ToList();
        }
        catch (OrleansConfigurationException ex)
        {
            throw new OrleansConfigurationException($"KurrentDB stream provider {_providerName} is invalid. {ex.Message}", ex);
        }
    }
}
