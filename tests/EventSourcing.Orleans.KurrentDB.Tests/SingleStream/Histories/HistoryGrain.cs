using Continuum.Domain.Orleans;
using Continuum.Orleans.Events;
using Continuum.TypeMapping;

using Orleans.Providers;

namespace Continuum.EventSourcing.Orleans.KurrentDB.Tests.SingleStream.Histories;

public interface IHistoryGrain : IEventDrivenGrain
{
    /// <summary>Adds the values in one append.</summary>
    Task AddAsync(params int[] values);

    Task<HistoryView> GetHistoryAsync();

    /// <summary>Gets events with <c>RetrieveConfirmedEvents</c>.</summary>
    Task<RetrievedEvents> RetrieveAsync(int fromVersion, int toVersion);

    Task RefreshAsync();

    Task DeactivateAsync();
}

public interface IWholeHistoryGrain : IHistoryGrain;

public interface ISnapshotHistoryGrain : IHistoryGrain;

public interface IRecentHistoryGrain : IHistoryGrain;

public interface IUnkeptHistoryGrain : IHistoryGrain;

public abstract class HistoryGrain(IServiceProvider serviceProvider)
    : EventDrivenGrain<HistoryState, HistoryAdded>(serviceProvider, "journaledGrainLog"), IHistoryGrain
{
    public async Task AddAsync(params int[] values)
    {
        RaiseEvents(values.Select(value => new HistoryAdded(value)));
        await ConfirmEvents();
    }

    public async Task<HistoryView> GetHistoryAsync()
    {
        var history = await GetConfirmedHistory();
        var again = await GetConfirmedHistory();
        return new HistoryView(history.Snapshot?.Values.ToArray(), history.FromVersion, history.Version, Version,
            Values(history.Events), AreSameObjects(history.Events, again.Events));
    }

    public async Task<RetrievedEvents> RetrieveAsync(int fromVersion, int toVersion)
    {
        var events = await RetrieveConfirmedEvents(fromVersion, toVersion);
        var again = await RetrieveConfirmedEvents(fromVersion, toVersion);
        return new RetrievedEvents(Values(events), AreSameObjects(events, again));
    }

    public Task RefreshAsync() => RefreshNow();

    public Task DeactivateAsync()
    {
        this.DeactivateOnIdle();
        return Task.CompletedTask;
    }

    private static int[] Values(IEnumerable<HistoryAdded> events) => [.. events.Select(@event => @event.Value)];

    // Events read from storage are new objects every time, so the same objects show that they came from memory.
    private static bool AreSameObjects(IReadOnlyList<HistoryAdded> first, IReadOnlyList<HistoryAdded> second)
        => first.Count == second.Count && first.Zip(second).All(pair => ReferenceEquals(pair.First, pair.Second));
}

[GrainType(GrainTypeName)]
[LogConsistencyProvider(ProviderName = ProviderConstants.DEFAULT_LOG_CONSISTENCY_PROVIDER_NAME)]
[KeepConfirmedEvents]
public sealed class WholeHistoryGrain(IServiceProvider serviceProvider) : HistoryGrain(serviceProvider), IWholeHistoryGrain
{
    public const string GrainTypeName = "wholehistory";
}

[GrainType(GrainTypeName)]
[LogConsistencyProvider(ProviderName = ProviderConstants.DEFAULT_LOG_CONSISTENCY_PROVIDER_NAME)]
[StorageProvider(ProviderName = Ledgers.SnapshotTestStorage.Name)]
[SnapshotEvery(5)]
[KeepConfirmedEvents]
public sealed class SnapshotHistoryGrain(IServiceProvider serviceProvider) : HistoryGrain(serviceProvider), ISnapshotHistoryGrain
{
    public const string GrainTypeName = "snapshothistory";
}

[GrainType(GrainTypeName)]
[LogConsistencyProvider(ProviderName = ProviderConstants.DEFAULT_LOG_CONSISTENCY_PROVIDER_NAME)]
[LoadMostRecentEventsOnly(3)]
[KeepConfirmedEvents]
public sealed class RecentHistoryGrain(IServiceProvider serviceProvider) : HistoryGrain(serviceProvider), IRecentHistoryGrain
{
    public const string GrainTypeName = "recenthistory";
}

/// <summary>A grain that does not keep its events, and loads only its most recent ones.</summary>
[GrainType(GrainTypeName)]
[LogConsistencyProvider(ProviderName = ProviderConstants.DEFAULT_LOG_CONSISTENCY_PROVIDER_NAME)]
[LoadMostRecentEventsOnly(3)]
public sealed class UnkeptHistoryGrain(IServiceProvider serviceProvider) : HistoryGrain(serviceProvider), IUnkeptHistoryGrain
{
    public const string GrainTypeName = "unkepthistory";
}

public interface IStateMachineHistoryGrain : IEventDrivenStateMachineGrain
{
    Task AddAsync(int value);

    /// <summary>Gets the kept values, or <see langword="null"/> when they did not come from memory.</summary>
    Task<int[]?> GetKeptValuesAsync();
}

[LogConsistencyProvider(ProviderName = ProviderConstants.DEFAULT_LOG_CONSISTENCY_PROVIDER_NAME)]
[KeepConfirmedEvents]
public sealed class StateMachineHistoryGrain(IServiceProvider serviceProvider)
    : EventDrivenStateMachineGrain<StateMachineHistoryState, HistoryAdded, HistoryStatus, HistoryCommand>(serviceProvider, "journaledGrainLog"), IStateMachineHistoryGrain
{
    public Task AddAsync(int value)
    {
        RaiseEvent(new HistoryAdded(value));
        return ConfirmEvents();
    }

    public async Task<int[]?> GetKeptValuesAsync()
    {
        var events = (await GetConfirmedHistory()).Events;
        var again = (await GetConfirmedHistory()).Events;
        return events.Zip(again).All(pair => ReferenceEquals(pair.First, pair.Second)) ? [.. events.Select(@event => @event.Value)] : null;
    }
}

[GenerateSerializer]
public sealed class HistoryState : EventDrivenState<HistoryState, HistoryAdded>
{
    public HistoryState() => On<HistoryAdded>(@event => Values.Add(@event.Value));

    [Id(0)]
    public List<int> Values { get; set; } = [];
}

public enum HistoryStatus { Empty, Started }

public enum HistoryCommand { Add }

[GenerateSerializer]
public sealed class StateMachineHistoryState : EventDrivenStateMachineState<StateMachineHistoryState, HistoryAdded, HistoryStatus, HistoryCommand>
{
    public StateMachineHistoryState() : base(HistoryStatus.Empty) { }

    protected override void ConfigureEventHandlers() => On<HistoryAdded>(_ => Status = HistoryStatus.Started);

    protected override void ConfigureStateMachine()
        => StateMachine.Configure(HistoryStatus.Empty).Permit(HistoryCommand.Add, HistoryStatus.Started);
}

[DomainEventType("Tests.HistoryAdded"), GenerateSerializer, Immutable]
public sealed record HistoryAdded(int Value);

/// <param name="Snapshot">The snapshot's values, or <see langword="null"/> without a snapshot.</param>
/// <param name="FromVersion">The version the history starts after.</param>
/// <param name="Version">The version the history reaches.</param>
/// <param name="GrainVersion">The grain's own version.</param>
/// <param name="Values">The values of the events.</param>
/// <param name="FromMemory">Whether the events were read from memory.</param>
[GenerateSerializer, Immutable]
public sealed record HistoryView(int[]? Snapshot, int FromVersion, int Version, int GrainVersion, int[] Values, bool FromMemory);

[GenerateSerializer, Immutable]
public sealed record RetrievedEvents(int[] Values, bool FromMemory);
