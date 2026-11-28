using Orleans.Runtime;

namespace Continuum.Streaming.Orleans;

/// <summary>
/// Identifies a stream that a <see cref="ProjectionGrain{TGrain, TState}"/> subscribes to explicitly.
/// </summary>
/// <remarks>
/// The provider is part of the identity because a stream namespace is not globally unique: the same namespace may
/// be carried by more than one provider, and a grain may consume streams from several of them. This type is only
/// meaningful for explicit subscriptions; for an implicit subscription the runtime selects both the provider and
/// the stream, so there is nothing for the grain to declare.
/// </remarks>
/// <param name="ProviderName">The name of the stream provider to subscribe through.</param>
/// <param name="StreamId">The identity of the stream to subscribe to.</param>
[Alias("Continuum.Streaming.StreamSubscriptionSource.V1"), GenerateSerializer, Immutable]
public readonly record struct StreamSubscriptionSource(string ProviderName, StreamId StreamId);

/// <summary>
/// The stored form of a <see cref="StreamSubscriptionSource"/>, made of plain strings so that any serializer can
/// store it.
/// </summary>
/// <remarks>
/// The stream namespace and key are stored as UTF-8 text, which every <see cref="StreamId"/> created from strings,
/// GUIDs or integers is.
/// </remarks>
/// <param name="ProviderName">The name of the stream provider to subscribe through.</param>
/// <param name="StreamNamespace">The namespace of the stream, or <see langword="null"/> if it has none.</param>
/// <param name="StreamKey">The key of the stream.</param>
[Alias("Continuum.Streaming.StoredStreamSubscription.V1"), GenerateSerializer, Immutable]
public readonly record struct StoredStreamSubscription(string ProviderName, string? StreamNamespace, string StreamKey)
{
    /// <summary>
    /// Creates the stored form of <paramref name="source"/>.
    /// </summary>
    public static StoredStreamSubscription From(StreamSubscriptionSource source)
        => new(source.ProviderName, source.StreamId.GetNamespace(), source.StreamId.GetKeyAsString());

    /// <summary>
    /// Recreates the subscription source this was stored from.
    /// </summary>
    public StreamSubscriptionSource ToSource() => new(ProviderName, StreamId.Create(StreamNamespace, StreamKey));
}
