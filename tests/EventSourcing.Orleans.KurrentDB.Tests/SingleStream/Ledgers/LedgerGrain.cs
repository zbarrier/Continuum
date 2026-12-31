using Continuum.Orleans.Events;
using Continuum.TypeMapping;

using Orleans.EventSourcing;
using Orleans.Providers;

namespace Continuum.EventSourcing.Orleans.KurrentDB.Tests.SingleStream.Ledgers;

public interface ILedgerGrain : IGrainWithStringKey
{
    Task<LedgerView> GetAsync();

    /// <summary>Adds the values in one append and returns the grain's version.</summary>
    Task<int> AddAsync(params int[] values);

    Task DeactivateAsync();
}

/// <summary>
///     A grain that saves a snapshot every 5 events. Its state keeps every value applied, so tests can see exactly which
///     events were applied on top of a snapshot.
/// </summary>
[GrainType(GrainTypeName)]
[LogConsistencyProvider(ProviderName = ProviderConstants.DEFAULT_LOG_CONSISTENCY_PROVIDER_NAME)]
[StorageProvider(ProviderName = SnapshotTestStorage.Name)]
[SnapshotEvery(SnapshotEventCount, Version = SnapshotVersion)]
public sealed class LedgerGrain : JournaledGrain<LedgerState, LedgerEntryAdded>, ILedgerGrain
{
    public const string GrainTypeName = "ledger";
    public const int SnapshotEventCount = 5;
    public const int SnapshotVersion = 2;

    public Task<LedgerView> GetAsync() => Task.FromResult(new LedgerView(Version, [.. State.Values]));

    public async Task<int> AddAsync(params int[] values)
    {
        RaiseEvents(values.Select(value => new LedgerEntryAdded(value)));
        await ConfirmEvents();
        return Version;
    }

    public Task DeactivateAsync()
    {
        this.DeactivateOnIdle();
        return Task.CompletedTask;
    }

    protected override void TransitionState(LedgerState state, LedgerEntryAdded @event) => state.Values.Add(@event.Value);
}

public interface IInvalidLedgerGrain : IGrainWithStringKey
{
    Task<int> GetVersionAsync();
}

/// <summary>A grain with two attributes that cannot be combined.</summary>
[LogConsistencyProvider(ProviderName = ProviderConstants.DEFAULT_LOG_CONSISTENCY_PROVIDER_NAME)]
[StorageProvider(ProviderName = SnapshotTestStorage.Name)]
[SnapshotEvery(5)]
[LoadMostRecentEventsOnly(3)]
public sealed class InvalidLedgerGrain : JournaledGrain<LedgerState, LedgerEntryAdded>, IInvalidLedgerGrain
{
    public Task<int> GetVersionAsync() => Task.FromResult(Version);
}

[GenerateSerializer]
public sealed class LedgerState
{
    [Id(0)]
    public List<int> Values { get; set; } = [];
}

[DomainEventType("Tests.LedgerEntryAdded"), GenerateSerializer, Immutable]
public sealed record LedgerEntryAdded(int Value);

[GenerateSerializer, Immutable]
public sealed record LedgerView(int Version, int[] Values);
