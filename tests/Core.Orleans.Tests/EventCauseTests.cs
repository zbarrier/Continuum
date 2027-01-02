using System.Text.Json;

using Continuum.Events;
using Continuum.Orleans.Events;

using Microsoft.Extensions.DependencyInjection;

using Orleans.Serialization;

namespace Continuum.Orleans.Tests;

public class EventCauseTests
{
    private static readonly EventCause First = new("process-1", "event-1");

    [Fact]
    public void Requires_A_Correlation_Id_And_Rejects_An_Empty_Causation_Id()
    {
        Assert.Throws<ArgumentNullException>(() => new EventCause(null!));
        Assert.Throws<ArgumentException>(() => new EventCause(""));
        Assert.Throws<ArgumentException>(() => new EventCause("process", ""));
    }

    [Fact]
    public void NewProcess_Has_A_New_Correlation_Id_And_No_Causation_Id()
    {
        var process = EventCause.NewProcess();

        Assert.NotEqual(process.CorrelationId, EventCause.NewProcess().CorrelationId);
        Assert.Null(process.CausationId);
    }

    [Theory]
    [InlineData("event-1")]
    [InlineData(null)]
    public void Round_Trips_Through_The_Orleans_Serializer(string? causationId)
    {
        using var services = new ServiceCollection().AddSerializer().BuildServiceProvider();
        var serializer = services.GetRequiredService<Serializer>();
        var cause = new EventCause("process-1", causationId);

        Assert.Equal(cause, serializer.Deserialize<EventCause>(serializer.SerializeToArray(cause)));
    }

    [Fact]
    public void Metadata_Round_Trips_Through_The_Orleans_And_Json_Serializers()
    {
        using var services = new ServiceCollection().AddSerializer().BuildServiceProvider();
        var serializer = services.GetRequiredService<Serializer>();
        var metadata = EventMetadata.Create(null, null, null, null, null, null, null, correlationId: "process-1", causationId: "event-1");

        foreach (var copy in new[]
                 {
                     serializer.Deserialize<EventMetadata>(serializer.SerializeToArray(metadata))!,
                     JsonSerializer.Deserialize<EventMetadata>(JsonSerializer.Serialize(metadata))!
                 })
        {
            Assert.Equal("process-1", copy.CorrelationId);
            Assert.Equal("event-1", copy.CausationId);
            Assert.Empty(copy);
        }
    }

    [Fact]
    public void Begin_Restores_The_Previous_Cause_When_Disposed()
    {
        Assert.Null(EventCauseContext.Current);
        using (EventCauseContext.Begin(First))
        {
            using (EventCauseContext.Begin(new EventCause("process-2")))
            {
                // The outer causation ID must not remain on a cause that has none.
                Assert.Equal(new EventCause("process-2"), EventCauseContext.Current);
            }
            Assert.Equal(First, EventCauseContext.Current);
        }
        Assert.Null(EventCauseContext.Current);
    }

    [Fact]
    public void Disposing_A_Scope_Again_Does_Not_Replace_A_Later_Cause()
    {
        var scope = EventCauseContext.Begin(First);
        scope.Dispose();
        using var later = EventCauseContext.Begin(new EventCause("process-2"));

        scope.Dispose();

        Assert.Equal("process-2", EventCauseContext.Current?.CorrelationId);
    }

    [Fact]
    public async Task EnsureStarted_Begins_A_Process_Only_When_There_Is_None()
    {
        await StartAsync();
        // The process belongs to the async method that began it.
        Assert.Null(EventCauseContext.Current);

        using var scope = EventCauseContext.Begin(First);
        EventCauseContext.EnsureStarted();
        Assert.Equal(First, EventCauseContext.Current);

        static async Task StartAsync()
        {
            EventCauseContext.EnsureStarted();
            var started = EventCauseContext.Current;
            Assert.NotNull(started);
            Assert.Null(started.CausationId);
            await Task.Yield();
            Assert.Equal(started, EventCauseContext.Current);
        }
    }
}
