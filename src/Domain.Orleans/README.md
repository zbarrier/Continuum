# Continuum.Domain.Orleans

[Microsoft Orleans](https://learn.microsoft.com/dotnet/orleans/) implementation of [Continuum.Domain](https://www.nuget.org/packages/Continuum.Domain): journaled event-driven grains, deep-copied stream transactions, multi-stream transactions, and [Stateless](https://github.com/dotnet-state-machine/stateless) state machines.

## Install

```
dotnet add package Continuum.Domain.Orleans
```

## Event-driven grain

```csharp
[GenerateSerializer]
public abstract record CounterEvent;

[GenerateSerializer]
public sealed record CounterIncremented([property: Id(0)] int By) : CounterEvent;

[GenerateSerializer]
public sealed class CounterState : EventDrivenState<CounterState, CounterEvent>
{
    public CounterState() => On<CounterIncremented>(e => Count += e.By);

    [Id(0)] public int Count { get; set; }
}

public sealed class CounterGrain(IServiceProvider services)
    : EventDrivenGrain<CounterState, CounterEvent>(services, "counters"), ICounterGrain
{
    public Task<Result<IStreamTransactionResponse>> Increment(int by)
        => Result.Success()
            .BindWithStreamTransaction(this, transaction => transaction.Apply(new CounterIncremented(by)));
}
```

Event handlers match the exact event type. The grain resolves `DeepCopier<TState>` and a keyed `ITypeMapper` (keyed by the `typeMapperKey` constructor argument) from the service provider, and needs a log-consistency provider configured. The type mapper only names events in command responses; the log-consistency provider stores events with its own type mapper and connection, so the key does not affect which database (or tenant connection) events go to. Every event-sourced grain in a silo normally passes the same key, such as the name its `AddDefaultTypeMapAttributeMappers` call used.

## State machine grain

```csharp
[GenerateSerializer]
public sealed class DoorState : EventDrivenStateMachineState<DoorState, DoorEvent, DoorStatus, DoorCommand>
{
    public DoorState() : base(DoorStatus.Closed) { }

    [Id(0)] public int OpenCount { get; set; }

    protected override void ConfigureEventHandlers()
    {
        On<DoorOpened>(_ =>
        {
            Status = DoorStatus.Open;
            OpenCount++;
        });
        On<DoorClosed>(_ => Status = DoorStatus.Closed);
    }

    protected override void ConfigureStateMachine()
    {
        StateMachine.Configure(DoorStatus.Closed).Permit(DoorCommand.Open, DoorStatus.Open);
        StateMachine.Configure(DoorStatus.Open).Permit(DoorCommand.Close, DoorStatus.Closed);
    }
}

public sealed class DoorGrain(IServiceProvider services)
    : EventDrivenStateMachineGrain<DoorState, DoorEvent, DoorStatus, DoorCommand>(services, "doors"), IDoorGrain
{
    public Task<Result<IStreamTransactionResponse>> Open()
        => Result.SuccessIf(State.StateMachine.CanFire(DoorCommand.Open), RequestErrors.NewFailedPrecondition("The door is already open."))
            .BindWithStreamTransaction(this, transaction => transaction.Apply(new DoorOpened()));
}
```

The state machine guards commands: the grain checks it (for example with `CanFire`) before applying an event. Applying an event never fires the state machine; its handler sets `Status`. Events are facts and do not carry a trigger, so replaying a stream cannot fail when transitions or guards change later, and entry/exit actions never run during replay. Do not call `Fire` on `StateMachine`; the status changes only through event handlers. The status is stored on the state, and the constructor builds the state machine over it and calls `ConfigureStateMachine`, so copies and deserialized states (including snapshots) always have their transitions.

## Transactions

`BindWithStreamTransaction` begins a stream transaction over a deep copy of the grain state, runs the callback, and saves the transaction. The grain's state only changes when the save succeeds, so a failed command leaves the grain unchanged without any rollback. Exceptions thrown by the callback or the save are logged through the grain's `Logger` and returned as failures.

`Apply` and `Evolve` on the transaction always apply events to the grain's own stream. To change other grains in the same atomic append (KurrentDB only), call `PrepareAsync` on the transaction:

```csharp
public Task<Result<IStreamTransactionResponse>> TransferAsync(string toAccountId, decimal amount)
    => Result.Success()
        .BindWithStreamTransaction(this, async transaction =>
        {
            transaction.Apply(new MoneyDebited(toAccountId, amount));
            var destination = GrainFactory.GetGrain<IAccountGrain>(toAccountId).AsReference<ITransactionParticipant>();
            return await transaction.PrepareAsync(destination, new CreditAccount(amount));
        });
```

A participant opts commands in with `OnTransaction<TCommand>(handler)`. The handler receives an `IStreamTransaction`, applies events without saving them, and those events are returned to the coordinator. Use the same handler from the participant's own command method so a direct call and a prepared call share their business logic.

Every saved event carries the normal transaction metadata. Multi-stream metadata and participant commit or rollback calls only happen when participants were prepared. When the coordinator prepares participants, it must apply at least one event to its own stream.

If another write changes one of the streams first, nothing is saved and the command returns an error with the code `ContinuumErrorCodes.OptimisticConcurrencyConflict`. Continuum does not retry it. To retry, call the whole command again so its checks run against the new state.

Participants are told about a commit with a one-way call. If that call is lost, the participant catches up when its timer fires, up to about 35 seconds later with the default timeout. To shorten that, set up a commit notification in your app: publish `transaction.TransactionId` to the participants on a stream after the command succeeds, and have each participant's stream handler call its own `CommitAsync(transactionId)`.

### Causes

Events record the cause of the command that produced them. When one command reacts to several events, pass each event's own cause to `Apply`, and they are still saved in one append:

```csharp
public Task<Result<IStreamTransactionResponse>> IssueAsync(IssueNumber[] requests)
    => Result.Success()
        .BindWithStreamTransaction(this, transaction =>
        {
            foreach (var request in requests)
            {
                transaction.Apply(new NumberIssued(request.OrderId), request.Cause);
            }
        });
```

A participant's events use the coordinator's current cause, not one passed to `Apply`. To give them another, wrap the `PrepareAsync` call in `EventCauseContext.Begin(cause)`. See [Following a business process](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans/README.md#following-a-business-process).

## Read models from the grain's own events

Grain state should hold only what commands need to decide. When a query needs more, build a read model from the grain's confirmed events with `GetConfirmedHistory()`:

```csharp
[KeepConfirmedEvents]
public sealed class CounterGrain(IServiceProvider services)
    : EventDrivenGrain<CounterState, CounterEvent>(services, "counters"), ICounterGrain
{
    [ReadOnly]
    public async Task<CounterHistory> GetHistory()
    {
        var history = await GetConfirmedHistory();
        var readModel = history.Snapshot is { } snapshot ? CounterHistory.From(snapshot) : CounterHistory.Empty;
        return history.Events.Aggregate(readModel, (current, @event) => current.Apply(@event));
    }
}
```

- `Snapshot` is only set for the rare grain with both `[SnapshotEvery]` and `[KeepConfirmedEvents]`. Other grains can ignore it and apply all of `Events`. `FromVersion` is the version before the first event, and `Version` the one the history reaches.
- `[KeepConfirmedEvents]` is optional. With it, the history comes from memory. Without it, every call reads the events from storage. It needs one of Continuum's log-consistency providers; others ignore it.
- The events stay in memory while the grain is active, so use the attribute for grains with short streams. See [Keeping confirmed events in memory](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans/README.md#keeping-confirmed-events-in-memory).
- A read model that starts from a snapshot can only use what the state holds about earlier events. If it needs more, add it to the state, or use a projection.
- The snapshot and events are shared with later queries, so never change them. Return your own read model, not the history.
- The history reaches the grain's current version. It does not look for newer events saved by others.

## Native AOT

The library is AOT-compatible, but Orleans itself doesn't yet support Native AOT at runtime.
