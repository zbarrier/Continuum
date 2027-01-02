namespace Continuum.Events;

/// <summary>
///     Why an event was produced: the business process it belongs to, and the event it is a reaction to.
/// </summary>
/// <remarks>
///     <para>
///         A process begins with a user or system action and continues through every reaction that follows from it. Its
///         events share a <see cref="CorrelationId" />, and each reaction's <see cref="CausationId" /> is the ID of the
///         event it reacts to, which together show what happened and in what order of cause.
///     </para>
///     <para>
///         This is not tracing. A trace follows one operation and is sampled; a process can run for days and every event
///         of it is recorded.
///     </para>
/// </remarks>
public sealed record EventCause
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="EventCause" /> class.
    /// </summary>
    /// <param name="correlationId">The process's ID.</param>
    /// <param name="causationId">The ID of the event being reacted to, or <see langword="null" /> when there is none.</param>
    /// <exception cref="ArgumentException">
    ///     <paramref name="correlationId" /> is null or empty, or <paramref name="causationId" /> is empty.
    /// </exception>
    public EventCause(string correlationId, string? causationId = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(correlationId);
        if (causationId is not null)
        {
            ArgumentException.ThrowIfNullOrEmpty(causationId);
        }
        CorrelationId = correlationId;
        CausationId = causationId;
    }

    /// <summary>
    ///     The ID of the business process, shared by every event in it.
    /// </summary>
    public string CorrelationId { get; }

    /// <summary>
    ///     The ID of the event being reacted to, or <see langword="null" /> for an event that is not a reaction, such as
    ///     one produced by a user's command.
    /// </summary>
    public string? CausationId { get; }

    /// <summary>
    ///     Begins a new process, which no event caused.
    /// </summary>
    public static EventCause NewProcess() => new(Guid.CreateVersion7().ToString());
}
