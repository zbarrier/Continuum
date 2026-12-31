# Continuum.Streaming.Orleans.TestHarness

Given/When/Then test harness for [Continuum.Streaming.Orleans](https://github.com/zbarrier/Continuum/blob/main/src/Streaming.Orleans/README.md) projection grains. The grains run in an Orleans `TestCluster`, and events are delivered straight to them, so no stream provider is needed.

## Install

```
dotnet add package Continuum.Streaming.Orleans.TestHarness
```

The harness uses xUnit v3 assertions.

## Set up a cluster

The harness needs a silo that runs in the test process, which is what `TestClusterBuilder` creates by default, and the grain storage your projections use:

```csharp
public sealed class SiloConfigurator : ISiloConfigurator
{
	public void Configure(ISiloBuilder siloBuilder) => siloBuilder.AddMemoryGrainStorageAsDefault();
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

## Write a test

For this projection:

```csharp
[GenerateSerializer]
public sealed class CounterTotalsState : HandlerProjectionState<CounterTotalsState>
{
	public CounterTotalsState() => On<CounterIncremented>((e, _) =>
	{
		Total += e.By;
		return true;
	});

	[Id(0)] public int Total { get; set; }
}

public sealed class CounterTotalsGrain(
	[PersistentState("totals")] IPersistentState<CounterTotalsState> storage,
	ILogger<CounterTotalsGrain> logger)
	: ProjectionGrain<CounterTotalsGrain, CounterTotalsState>(storage, logger), ICounterTotalsGrain
{
	public Task<Result<CounterTotal>> GetTotal()
		=> Task.FromResult(Result.Success(new CounterTotal(State.Total)));
}
```

derive from `ProjectionGrainTestHarness`, with a new grain key for every test:

```csharp
public sealed class CounterTotalsTests(ClusterFixture fixture)
	: ProjectionGrainTestHarness<ICounterTotalsGrain, CounterTotalsGrain, CounterTotalsState>(
		fixture.Cluster, Guid.NewGuid().ToString()),
	  IClassFixture<ClusterFixture>
{
	[Fact]
	public async Task CounterIncremented_AddsToTheTotal()
	{
		await Given(new CounterIncremented(2), new CounterIncremented(3));

		Then(state => Assert.Equal(5, state.Total));
	}

	[Fact]
	public async Task GetTotal_ReturnsTheTotal()
	{
		await Given(new CounterIncremented(2));

		await When(() => Grain.GetTotal());

		Then<CounterTotal>(total => Assert.Equal(2, total.Count));
	}
}
```

A test checks one of two things, never both:

- **The state:** `Given`, then `Then(state => ...)`.
- **A query:** `Given`, `When`, then `Then<TValue>(...)`, `ThenError(...)` or `ThenException(...)`.

## Default checks

Subscriptions can deliver an event more than once, so every test also checks that the projection copes with it:

| Property | Default | Checks that |
| --- | --- | --- |
| `CheckDuplicateDelivery` | `true` | Delivering an event a second time doesn't write the state. |
| `CheckReplayAfterReactivation` | `true` | Delivering earlier events again doesn't write the state either, after the grain has been deactivated and has read its state from storage. |

Set one to `false` to turn it off.

## Event details

Each event is delivered in its own batch, with increasing positions. If the projection uses an event's metadata, stream name or timestamp, override `CreateStreamedEvent` to set them.

## What it doesn't cover

The harness bypasses the streams, so it doesn't show that the grain is subscribed to the right one. Keep one test for each projection that produces an event on its stream.
