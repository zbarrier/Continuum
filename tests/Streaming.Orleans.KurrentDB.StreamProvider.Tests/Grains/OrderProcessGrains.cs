using Continuum.Domain.Orleans;
using Continuum.Events;
using Continuum.Orleans.Events;
using Continuum.TypeMapping;

using Orleans.Providers;
using Orleans.Streams;
using Orleans.Streams.Core;

namespace Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Tests.Grains;

public interface IProcessOrderGrain : IEventDrivenGrain
{
    Task SubmitAsync();
}

public interface IProcessNumberGrain : IEventDrivenGrain
{
    /// <summary>Issues every order its number in one append.</summary>
    Task IssueAsync(ProcessNumberRequest[] requests);
}

/// <summary>An order that reacts to the number another grain issues it, which arrives on its own stream.</summary>
[GrainType(Constants.ProcessOrderStreamPrefix)]
[ImplicitStreamSubscription(Constants.ImplicitProviderName + ":" + Constants.ProcessOrderStreamPrefix)]
[LogConsistencyProvider(ProviderName = ProviderConstants.DEFAULT_LOG_CONSISTENCY_PROVIDER_NAME)]
public sealed class ProcessOrderGrain(IServiceProvider serviceProvider)
    : EventDrivenGrain<ProcessState, ProcessStep>(serviceProvider, "journaledGrainLog"), IProcessOrderGrain, IStreamSubscriptionObserver
{
    public Task SubmitAsync() => RecordAsync(ProcessStep.Submitted);

    public async Task OnSubscribed(IStreamSubscriptionHandleFactory handleFactory)
        => await handleFactory.Create<IStreamedEvent<object>>().ResumeAsync((streamedEvent, _) => ReactAsync(streamedEvent));

    private async Task ReactAsync(IStreamedEvent<object> streamedEvent)
    {
        using var reaction = streamedEvent.BeginReaction();
        if (streamedEvent.Event is ProcessStep { Name: ProcessStep.Issued } && !State.Steps.Contains(ProcessStep.Assigned))
        {
            await RecordAsync(ProcessStep.Assigned);
        }
    }

    private Task RecordAsync(string step)
    {
        RaiseEvent(new ProcessStep(step, this.GetPrimaryKeyString()));
        return ConfirmEvents();
    }
}

[GrainType(Constants.ProcessNumberStreamPrefix)]
[LogConsistencyProvider(ProviderName = ProviderConstants.DEFAULT_LOG_CONSISTENCY_PROVIDER_NAME)]
public sealed class ProcessNumberGrain(IServiceProvider serviceProvider)
    : EventDrivenGrain<ProcessState, ProcessStep>(serviceProvider, "journaledGrainLog"), IProcessNumberGrain
{
    public async Task IssueAsync(ProcessNumberRequest[] requests)
    {
        await using var transaction = BeginStreamTransaction();
        foreach (var request in requests)
        {
            transaction.Apply(new ProcessStep(ProcessStep.Issued, request.OrderId), request.Cause);
        }
        if ((await SaveChanges(transaction)).IsFailure)
        {
            throw new InvalidOperationException("The numbers were not saved.");
        }
    }

    protected override IReadOnlyList<StreamTarget> GetStreamTargets(object @event)
        => [StreamTarget.Event(GrainFactory.GetGrain<IProcessOrderGrain>(((ProcessStep)@event).OrderId).GetGrainId())];
}

[GenerateSerializer]
public sealed class ProcessState : EventDrivenState<ProcessState, ProcessStep>
{
    public ProcessState() => On<ProcessStep>(step => Steps.Add(step.Name));

    [Id(0)]
    public List<string> Steps { get; set; } = [];
}

[DomainEventType("Tests.ProcessStep"), GenerateSerializer, Immutable]
public sealed record ProcessStep(string Name, string OrderId)
{
    public const string Submitted = "submitted";
    public const string Issued = "issued";
    public const string Assigned = "assigned";
}

[GenerateSerializer, Immutable]
public sealed record ProcessNumberRequest(string OrderId, EventCause Cause);
