using Continuum.Streaming;

using Raven.Client.Documents;
using Raven.Client.Exceptions;

namespace GetRDone.Orders.Projections.RavenDB;

/// <summary>
///     The checkpoint store of the subscriptions that run a <see cref="RavenDBProjection"/>. It reads and writes the same
///     <see cref="ProjectionCheckpoint"/> the projection saves with each batch, so the subscription resumes right after the
///     last batch saved.
/// </summary>
/// <remarks>
///     The subscription also stores its checkpoint now and then, and its position can be past the last event projected
///     (events the filter skipped), so the store only ever moves the checkpoint forward.
/// </remarks>
public sealed class RavenDBCheckpointStore(IDocumentStore store) : ICheckpointStore<ulong>
{
    public async Task<ulong?> GetLastCheckpointAsync(string subscriptionName, string partitionId, CancellationToken cancellationToken = default)
    {
        using var session = store.OpenAsyncSession();
        var checkpoint = await session.LoadAsync<ProjectionCheckpoint>(ProjectionCheckpoint.IdFor(subscriptionName, partitionId), cancellationToken);
        return checkpoint?.Position;
    }

    public async Task StoreCheckpointAsync(string subscriptionName, string partitionId, ulong streamPosition, CancellationToken cancellationToken = default)
    {
        var id = ProjectionCheckpoint.IdFor(subscriptionName, partitionId);
        while (true)
        {
            using var session = store.OpenAsyncSession();
            session.Advanced.UseOptimisticConcurrency = true;
            var checkpoint = await session.LoadAsync<ProjectionCheckpoint>(id, cancellationToken);
            if (checkpoint is null)
            {
                // An empty change vector saves it only if no other writer has created it since.
                await session.StoreAsync(new ProjectionCheckpoint { Id = id, Position = streamPosition }, string.Empty, id, cancellationToken);
            }
            else if (checkpoint.Position < streamPosition)
            {
                checkpoint.Position = streamPosition;
            }
            else
            {
                return;
            }

            try
            {
                await session.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (ConcurrencyException)
            {
                // The projection saved a batch in between; load its checkpoint again.
            }
        }
    }
}
