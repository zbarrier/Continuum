using Continuum.Streaming.Orleans;

using Microsoft.Extensions.Logging;

using Orleans.Runtime;

namespace Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Tests.Grains;

/// <summary>
///     A projection that is activated by the runtime when an event arrives on its stream, rather than by a caller.
/// </summary>
/// <remarks>
///     The attribute names the stream namespace, and the runtime activates the grain whose key equals the stream key
///     and then supplies the subscription through <c>OnSubscribed</c>. The grain therefore declares no explicit
///     subscription: the provider and stream are both chosen by the runtime, so overriding
///     <see cref="ProjectionGrain{TGrain, TState}.Subscriptions" /> would create a second, duplicate subscription.
/// </remarks>
[ImplicitStreamSubscription(Constants.ImplicitStreamNamespace)]
[ImplicitStreamSubscription(Constants.ReplayStreamNamespace)]
public class ImplicitChatProjectionGrain
    : ProjectionGrain<ImplicitChatProjectionGrain, ImplicitChatProjectionState>, IImplicitChatProjectionGrain
{
    private readonly List<int> _batchSizes = [];

    public ImplicitChatProjectionGrain(
        [PersistentState("ImplicitChatProjection", "MemoryStorageProvider")] IPersistentState<ImplicitChatProjectionState> storage,
        ILogger<ImplicitChatProjectionGrain> logger)
        : base(storage, logger)
    {
    }

    public Task<string[]> GetAuthors() => Task.FromResult(State.Authors.ToArray());

    public Task<int[]> GetBatchSizes() => Task.FromResult(_batchSizes.ToArray());

    protected override Task ApplyAsync(IReadOnlyList<IStreamedEvent<object>> streamedEvents)
    {
        _batchSizes.Add(streamedEvents.Count);
        return base.ApplyAsync(streamedEvents);
    }
}

/// <summary>
///     Projection state for <see cref="ImplicitChatProjectionGrain" />.
/// </summary>
/// <remarks>
///     Deliberately its own type rather than a reuse of the explicitly subscribed grain's state. The two grains are
///     exercised by unrelated tests, so sharing a state type would let a change made for one silently alter the other,
///     and it would give both grains the same Orleans serializer identity for what are logically separate read models.
/// </remarks>
[GenerateSerializer]
public class ImplicitChatProjectionState : ProjectionState<ImplicitChatProjectionState>
{
    [Id(0)] public List<string> Authors { get; init; } = new();

    protected override Task<bool> Handle(IStreamedEvent<object> streamedEvent)
    {
        if (streamedEvent.Event is not ChatMessage message)
        {
            return Task.FromResult(false);
        }

        Authors.Add(message.Author);
        return Task.FromResult(true);
    }
}
