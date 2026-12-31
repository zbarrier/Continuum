# Continuum.Domain.Orleans.TestHarness

Given/When/Then test harnesses for [Continuum.Domain.Orleans](https://github.com/zbarrier/Continuum/blob/main/src/Domain.Orleans/README.md) event-driven and state machine grains. The grains run in an Orleans `TestCluster`.

## Install

```
dotnet add package Continuum.Domain.Orleans.TestHarness
```

The harnesses use xUnit v3 assertions.

## Set up a cluster

Tests that don't use multi-stream transactions can keep everything in memory:

```csharp
public sealed class SiloConfigurator : ISiloConfigurator
{
	public void Configure(ISiloBuilder siloBuilder)
	{
		siloBuilder.AddMemoryGrainStorageAsDefault();
		siloBuilder.AddLogStorageBasedLogConsistencyProvider("EventLog");
		siloBuilder.Services.AddDefaultTypeMapAttributeMappers("counters", TypeMapKinds.DomainEvent);
	}
}

public sealed class ClusterFixture : IAsyncLifetime
{
	public TestCluster Cluster { get; } = new TestClusterBuilder(1)
		.AddSiloBuilderConfigurator<SiloConfigurator>()
		.Build();

	public async ValueTask InitializeAsync() => await Cluster.DeployAsync();

	public async ValueTask DisposeAsync() => await Cluster.StopAllSilosAsync();
}
```

Use the log consistency provider name your grains ask for, and the type mapper key they pass to their base class. Multi-stream transactions need [Continuum.EventSourcing.Orleans.KurrentDB](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans.KurrentDB/README.md) and a running KurrentDB.

## Write a test

Derive from `EventDrivenGrainTestHarness`, or from `EventDrivenStateMachineGrainTestHarness` for state machine grains. Use a new grain key for every test, so tests never share events:

```csharp
public sealed class CounterTests(ClusterFixture fixture)
	: EventDrivenGrainTestHarness<ICounterGrain, CounterGrain, CounterState, CounterEvent>(
		fixture.Cluster, Guid.NewGuid().ToString()),
	  IClassFixture<ClusterFixture>
{
	private ICounterGrain Counter => Cluster.GrainFactory.GetGrain<ICounterGrain>(GrainId);

	[Fact]
	public async Task Increment_AddsToTheCount()
	{
		await Given(new CounterIncremented(2));

		await When(() => Counter.Increment(3));

		Then<IncrementResponse>(changes =>
		{
			var change = Assert.IsType<Change>(Assert.Single(changes));
			Assert.Equal(new CounterIncremented(3), change.Event);
		});
	}

	[Fact]
	public async Task Increment_RejectsZero()
	{
		await Given();

		await When(() => Counter.Increment(0));

		ThenError<RequestError>(error => Assert.Equal(ErrorCodes.InvalidArgument, error.Code));
	}

	[Fact]
	public async Task GetTotal_ReturnsTheSum()
	{
		await Given(new CounterIncremented(2), new CounterIncremented(3));

		await WhenQuery(() => Counter.GetTotal());

		ThenQuery<CounterTotal>(total => Assert.Equal(5, total.Count));
	}
}
```

| Method | Does |
| --- | --- |
| `Given(events)` | Saves the events to the grain before the test acts on it. |
| `When(command)` | Runs a command, once per test. Its response must derive from `CommandResponseWithChangesBase`. |
| `Then<TResponse>(...)` | Checks the events the command saved, or its response. |
| `await ThenNoChanges()` | Checks that the command saved no events. |
| `ThenError<TError>(...)` | Checks the error the command returned. |
| `ThenException<T>()` | Checks the exception the command threw. |
| `WhenQuery(query)`, `ThenQuery<TValue>(...)` | Runs a query and checks its value. |

## Multi-stream transactions

When a command also changes other grains, give those grains their events before `When` and check them afterwards:

```csharp
await GivenParticipant<AccountGrain>(savingsKey, new AccountOpened(), new MoneyDeposited(100));

await When(() => Checking.TransferFrom(savingsKey, 40));

await ThenParticipant<AccountGrain>(savingsKey, events =>
	Assert.Equal(new MoneyWithdrawn(40), Assert.Single(events)));
```

`await ThenNoChanges<AccountGrain>(savingsKey)` checks that a participant wasn't changed.
