using Orleans.EventSourcing;
using Orleans.Providers;

namespace Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Tests.Grains;

public interface IReplayChatGrain : IGrainWithStringKey
{
    Task SendAsync(ChatMessage message);
}

/// <summary>
///     An event-sourced grain whose events are read by the replay provider.
/// </summary>
[GrainType(Constants.ReplayStreamPrefix)]
[LogConsistencyProvider(ProviderName = ProviderConstants.DEFAULT_LOG_CONSISTENCY_PROVIDER_NAME)]
public sealed class ReplayChatGrain : JournaledGrain<ReplayChatState, ChatMessage>, IReplayChatGrain
{
    public Task SendAsync(ChatMessage message)
    {
        RaiseEvent(message);
        return ConfirmEvents();
    }

    protected override void TransitionState(ReplayChatState state, ChatMessage @event) => state.Count++;
}

[GenerateSerializer]
public sealed class ReplayChatState
{
    [Id(0)]
    public int Count { get; set; }
}
