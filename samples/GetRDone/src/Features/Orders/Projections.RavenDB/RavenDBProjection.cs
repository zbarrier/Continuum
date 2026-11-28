using Raven.Client.Documents;
using Raven.Client.Documents.Session;

namespace GetRDone.Orders.Projections.RavenDB;

/// <summary>
///     Projects a subscription's batches of events into RavenDB documents, saving each batch's documents and the
///     subscription's <see cref="ProjectionCheckpoint"/> in one transaction, so a batch is applied exactly once: the
///     documents can never be ahead of or behind the checkpoint. Run it from a subscription whose checkpoint store is a
///     <see cref="RavenDBCheckpointStore"/> on the same database.
/// </summary>
/// <remarks>
///     Every save is checked for concurrent changes, so a second writer (such as a second instance of the subscription)
///     fails its save instead of overwriting. The failed batch is retried, and skips the events already saved.
/// </remarks>
public abstract class RavenDBProjection(IDocumentStore store)
{
    /// <summary>
    ///     Applies the events after the subscription's checkpoint and saves them with the position of the last event.
    /// </summary>
    /// <param name="subscriptionName">The subscription, which names its checkpoint.</param>
    /// <param name="partitionId">The partition of the subscription the events are from.</param>
    /// <param name="events">The batch's events, in position order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task ProjectAsync(string subscriptionName, string partitionId, IReadOnlyList<ProjectedEvent> events,
        CancellationToken cancellationToken = default)
    {
        using var session = store.OpenAsyncSession();
        session.Advanced.UseOptimisticConcurrency = true;

        var checkpointId = ProjectionCheckpoint.IdFor(subscriptionName, partitionId);
        var checkpoint = await session.LoadAsync<ProjectionCheckpoint>(checkpointId, cancellationToken);
        var newEvents = checkpoint is null ? events : events.Where(projected => projected.Position > checkpoint.Position).ToArray();
        if (newEvents.Count == 0)
        {
            return;
        }

        await ApplyAsync(session, newEvents.Select(projected => projected.Event).ToArray(), cancellationToken);

        if (checkpoint is null)
        {
            checkpoint = new ProjectionCheckpoint { Id = checkpointId };
            await session.StoreAsync(checkpoint, string.Empty, checkpointId, cancellationToken);
        }
        checkpoint.Position = newEvents[^1].Position;

        await session.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    ///     Applies the events to the documents they change, loading and storing them in <paramref name="session"/>, which the
    ///     projection saves afterwards. Store a new document with an empty change vector
    ///     (<c>StoreAsync(document, string.Empty, id)</c>), so a concurrent writer's document is never overwritten.
    /// </summary>
    protected abstract Task ApplyAsync(IAsyncDocumentSession session, IReadOnlyList<object> events, CancellationToken cancellationToken);
}
