using Continuum;
using Continuum.Streaming.Orleans.KurrentDB.Configuration;

using KurrentDB.Client;

namespace Orleans.Configuration;

/// <summary>
///     KurrentDB settings.
/// </summary>
public class KurrentDBOptions
{
    /// <summary>
    ///     The names of the KurrentDB connections to use, or empty for every connection registered with the application.
    ///     A catch-up subscription runs once per connection, each with its own checkpoint. Persistent subscriptions run
    ///     on exactly one connection, so name it here when several are registered.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A connection is a <see cref="KurrentDBClient" /> registered as a keyed service. Names pointing at the same
    ///         database count as one connection: the first is used and the others are ignored with a warning. Limit the
    ///         connections when one is not meant to be read, for example one that only stores checkpoints.
    ///     </para>
    ///     <para>
    ///         Every silo must register the same connections.
    ///     </para>
    /// </remarks>
    public List<string> ConnectionNames { get; set; } = [];

    /// <summary>
    ///     The credentials that have permissions to create persistent subscriptions and append/read events.
    ///     <c>UseDefault</c> should be true for insecure localhost connections.
    /// </summary>
    [Redact]
    public KurrentDBSubscriptionCredentialsOptions Credentials { get; set; } = new();

    /// <summary>
    ///     The name the cache monitor reports for this stream provider. Defaults to the stream provider name.
    /// </summary>
    public string Name { get; set; } = null!;

    /// <summary>
    ///     The queue names (aka stream names) of KurrentDB. A catch-up subscription has exactly one, read on each connection.
    /// </summary>
    public List<string> Queues { get; set; } = new();
}
