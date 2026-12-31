namespace Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions;

/// <summary>
///     Tells a catch-up subscription, and the scoped services it uses, which KurrentDB connection they work for.
/// </summary>
/// <remarks>
///     A registered subscription runs once per connection, each in its own dependency injection scope. Register the
///     handlers it uses as scoped, so each connection gets its own, and inject this to learn the connection.
/// </remarks>
public sealed class KurrentDBSubscriptionContext
{
    private string? _connectionName;

    internal KurrentDBSubscriptionContext()
    {
    }

    /// <summary>
    ///     Initializes a new instance of the context for a connection, to create a subscription or handler without the host.
    /// </summary>
    /// <param name="connectionName">The connection name.</param>
    public KurrentDBSubscriptionContext(string connectionName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionName);
        _connectionName = connectionName;
    }

    /// <summary>
    ///     The name of the KurrentDB connection the subscription reads from.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown outside the scope of a subscription.</exception>
    public string ConnectionName
    {
        get => _connectionName ?? throw new InvalidOperationException($"{nameof(KurrentDBSubscriptionContext)} is only available in the scope of a running catch-up subscription.");
        internal set => _connectionName = value;
    }
}
