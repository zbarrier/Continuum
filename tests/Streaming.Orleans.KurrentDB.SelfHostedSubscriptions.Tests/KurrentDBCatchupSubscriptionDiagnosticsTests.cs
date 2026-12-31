using System.Diagnostics.Metrics;

using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Diagnostics;

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Tests;

/// <summary>
/// Verifies that the health check reflects the worst subscription state and that metrics are published under the
/// documented meter.
/// </summary>
public class KurrentDBCatchupSubscriptionDiagnosticsTests
{
    private static Task<HealthCheckResult> CheckAsync(KurrentDBCatchupSubscriptionStatusRegistry registry)
    {
        var healthCheck = new KurrentDBCatchupSubscriptionsHealthCheck(registry);
        var context = new HealthCheckContext
        {
            Registration = new HealthCheckRegistration("test", healthCheck, HealthStatus.Unhealthy, null)
        };
        return healthCheck.CheckHealthAsync(context, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Is_healthy_when_every_subscription_is_running()
    {
        var registry = new KurrentDBCatchupSubscriptionStatusRegistry();
        registry.Report(new("Orders", "kurrentdb", KurrentDBCatchupSubscriptionState.Running));
        registry.Report(new("Invoices", "kurrentdb", KurrentDBCatchupSubscriptionState.Running));

        var result = await CheckAsync(registry);

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Equal("Running", result.Data["kurrentdb/Orders"]);
    }

    [Theory]
    [InlineData(KurrentDBCatchupSubscriptionState.Reconnecting)]
    [InlineData(KurrentDBCatchupSubscriptionState.Retrying)]
    public async Task Is_degraded_while_a_subscription_is_recovering(KurrentDBCatchupSubscriptionState state)
    {
        var registry = new KurrentDBCatchupSubscriptionStatusRegistry();
        registry.Report(new("Orders", "kurrentdb", KurrentDBCatchupSubscriptionState.Running));
        registry.Report(new("Invoices", "kurrentdb", state, "waiting"));

        var result = await CheckAsync(registry);

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains("Invoices", result.Description);
    }

    [Fact]
    public async Task Is_unhealthy_when_any_subscription_has_faulted()
    {
        var registry = new KurrentDBCatchupSubscriptionStatusRegistry();
        var error = new InvalidOperationException("bad data");
        registry.Report(new("Orders", "kurrentdb", KurrentDBCatchupSubscriptionState.Retrying));
        registry.Report(new("Invoices", "kurrentdb", KurrentDBCatchupSubscriptionState.Faulted, "batch from 10 to 20", error));

        var result = await CheckAsync(registry);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Contains("Invoices", result.Description);
        Assert.Contains("batch from 10 to 20", result.Description);
        Assert.Same(error, result.Exception);
    }

    [Fact]
    public void Publishes_counters_and_state_gauge_tagged_with_the_subscription_and_connection_names()
    {
        var registry = new KurrentDBCatchupSubscriptionStatusRegistry();
        registry.Report(new("Orders", "kurrentdb", KurrentDBCatchupSubscriptionState.Faulted));
        using var metrics = new KurrentDBCatchupSubscriptionMetrics(registry);
        var recorded = new List<(string Name, long Value, object? Subscription)>();
        var states = new List<(long Value, object? Subscription, object? State)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == KurrentDBCatchupSubscriptionMetrics.MeterName)
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        var dbSystems = new HashSet<object?>();
        var connections = new HashSet<object?>();
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            dbSystems.Add(Tag(tags, "db.system.name"));
            connections.Add(Tag(tags, "continuum.connection.name"));
            recorded.Add((instrument.Name, value, Tag(tags, "continuum.subscription.name")));
        });
        listener.SetMeasurementEventCallback<double>((_, _, tags, _) =>
        {
            dbSystems.Add(Tag(tags, "db.system.name"));
            connections.Add(Tag(tags, "continuum.connection.name"));
        });
        listener.SetMeasurementEventCallback<int>((_, value, tags, _) =>
        {
            dbSystems.Add(Tag(tags, "db.system.name"));
            connections.Add(Tag(tags, "continuum.connection.name"));
            states.Add((value, Tag(tags, "continuum.subscription.name"), Tag(tags, "continuum.subscription.state")));
        });
        listener.Start();

        metrics.BatchProcessed("Orders", "kurrentdb", 3, TimeSpan.FromMilliseconds(5));
        metrics.BatchRetried("Orders", "kurrentdb");
        metrics.Reconnected("Orders", "kurrentdb");
        metrics.Failed("Orders", "kurrentdb");
        listener.RecordObservableInstruments();

        Assert.Contains(("continuum.subscription.events.processed", 3L, (object?)"Orders"), recorded);
        Assert.Contains(("continuum.subscription.batches.processed", 1L, (object?)"Orders"), recorded);
        Assert.Contains(("continuum.subscription.batch.retries", 1L, (object?)"Orders"), recorded);
        Assert.Contains(("continuum.subscription.reconnects", 1L, (object?)"Orders"), recorded);
        Assert.Contains(("continuum.subscription.failures", 1L, (object?)"Orders"), recorded);
        Assert.Contains((1L, (object?)"Orders", (object?)"faulted"), states);
        Assert.Contains((0L, (object?)"Orders", (object?)"running"), states);
        Assert.Single(states, state => state.Value == 1 && Equals(state.Subscription, "Orders"));
        Assert.Equal(["kurrentdb"], dbSystems);
        Assert.Equal(["kurrentdb"], connections);
    }

    [Fact]
    public async Task Tracks_a_subscription_separately_on_each_connection()
    {
        var registry = new KurrentDBCatchupSubscriptionStatusRegistry();
        registry.Report(new("Orders", "shared", KurrentDBCatchupSubscriptionState.Running));
        registry.Report(new("Orders", "dedicated", KurrentDBCatchupSubscriptionState.Faulted, "bad data"));

        var result = await CheckAsync(registry);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Contains("dedicated", result.Description);
        Assert.DoesNotContain("shared", result.Description);
        Assert.Equal("Running", result.Data["shared/Orders"]);
        Assert.Equal("Faulted", result.Data["dedicated/Orders"]);
        Assert.True(registry.TryGetStatus("Orders", "shared", out var status));
        Assert.Equal(KurrentDBCatchupSubscriptionState.Running, status!.State);
    }

    private static object? Tag(ReadOnlySpan<KeyValuePair<string, object?>> tags, string key)
    {
        foreach (var tag in tags)
        {
            if (tag.Key == key)
            {
                return tag.Value;
            }
        }
        return null;
    }
}
