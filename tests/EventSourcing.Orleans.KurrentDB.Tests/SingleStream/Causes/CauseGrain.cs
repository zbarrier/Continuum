using Continuum.Domain.Orleans;
using Continuum.Events;
using Continuum.Orleans.Events;
using Continuum.TypeMapping;

using Orleans.Concurrency;
using Orleans.Providers;

namespace Continuum.EventSourcing.Orleans.KurrentDB.Tests.SingleStream.Causes;

public interface ICauseGrain : IEventDrivenGrain
{
    Task RaiseAsync(int value);

    /// <summary>Raises a value here and then on another grain.</summary>
    Task RaiseHereAndAsync(ICauseGrain other, int value);

    /// <summary>Raises each value under its own cause before any of them is saved.</summary>
    Task RaiseTogetherAsync(CausedValue[] values);

    /// <summary>Saves the values in one stream transaction, each with its own cause or, without one, the command's.</summary>
    Task ApplyAsync(CausedValue[] values);

    /// <summary>Saves a value from a timer instead of from this call.</summary>
    Task RaiseFromTimerAsync(int value);

    /// <summary>Gets the cause this query runs with.</summary>
    [ReadOnly]
    Task<EventCause?> GetCurrentCauseAsync();
}

[GrainType(GrainTypeName)]
[LogConsistencyProvider(ProviderName = ProviderConstants.DEFAULT_LOG_CONSISTENCY_PROVIDER_NAME)]
public sealed class CauseGrain(IServiceProvider serviceProvider)
    : EventDrivenGrain<CauseState, CauseRecorded>(serviceProvider, "journaledGrainLog"), ICauseGrain
{
    public const string GrainTypeName = "cause";

    public Task RaiseAsync(int value)
    {
        RaiseEvent(new CauseRecorded(value));
        return ConfirmEvents();
    }

    public async Task RaiseHereAndAsync(ICauseGrain other, int value)
    {
        await RaiseAsync(value);
        await other.RaiseAsync(value);
    }

    public Task RaiseTogetherAsync(CausedValue[] values)
    {
        foreach (var value in values)
        {
            using var scope = EventCauseContext.Begin(value.Cause!);
            RaiseEvent(new CauseRecorded(value.Value));
        }
        return ConfirmEvents();
    }

    public async Task ApplyAsync(CausedValue[] values)
    {
        await using var transaction = BeginStreamTransaction();
        foreach (var value in values)
        {
            if (value.Cause is { } cause)
            {
                transaction.Apply(new CauseRecorded(value.Value), cause);
            }
            else
            {
                transaction.Apply(new CauseRecorded(value.Value));
            }
        }
        if ((await SaveChanges(transaction)).IsFailure)
        {
            throw new InvalidOperationException("The values were not saved.");
        }
    }

    public Task RaiseFromTimerAsync(int value)
    {
        this.RegisterGrainTimer(_ => RaiseAsync(value), new GrainTimerCreationOptions(TimeSpan.Zero, Timeout.InfiniteTimeSpan));
        return Task.CompletedTask;
    }

    public Task<EventCause?> GetCurrentCauseAsync() => Task.FromResult(EventCauseContext.Current);
}

[GenerateSerializer]
public sealed class CauseState : EventDrivenState<CauseState, CauseRecorded>
{
    public CauseState() => On<CauseRecorded>(@event => Last = @event.Value);

    [Id(0)]
    public int Last { get; set; }
}

[DomainEventType("Tests.CauseRecorded"), GenerateSerializer, Immutable]
public sealed record CauseRecorded(int Value);

[GenerateSerializer, Immutable]
public sealed record CausedValue(int Value, EventCause? Cause = null);
