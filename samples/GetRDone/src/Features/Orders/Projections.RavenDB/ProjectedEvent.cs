namespace GetRDone.Orders.Projections.RavenDB;

/// <summary>An event to project, with its position in the subscription.</summary>
/// <param name="Position">The event's position, which a later event's is always greater than.</param>
/// <param name="Event">The event.</param>
public readonly record struct ProjectedEvent(ulong Position, object Event);
