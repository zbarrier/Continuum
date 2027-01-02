using Continuum.Events;

namespace Continuum.Orleans.Events;

/// <summary>
///     Orleans surrogate for <see cref="EventCause"/>.
/// </summary>
[GenerateSerializer, Immutable, Alias("Continuum.EventCause")]
public struct EventCauseSurrogate
{
    /// <summary>The ID of the business process.</summary>
    [Id(0)] public string CorrelationId;
    /// <summary>The ID of the event being reacted to, if any.</summary>
    [Id(1)] public string? CausationId;
}

/// <summary>
///     Converts between <see cref="EventCause"/> and <see cref="EventCauseSurrogate"/>.
/// </summary>
[RegisterConverter]
public sealed class EventCauseSurrogateConverter : IConverter<EventCause, EventCauseSurrogate>
{
    /// <inheritdoc/>
    public EventCause ConvertFromSurrogate(in EventCauseSurrogate surrogate) =>
        new(surrogate.CorrelationId, surrogate.CausationId);

    /// <inheritdoc/>
    public EventCauseSurrogate ConvertToSurrogate(in EventCause value) =>
        new() { CorrelationId = value.CorrelationId, CausationId = value.CausationId };
}
