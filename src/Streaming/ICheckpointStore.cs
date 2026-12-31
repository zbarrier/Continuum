namespace Continuum.Streaming;

/// <summary>
/// Persists the last processed position of named subscriptions, per source connection and stream partition.
/// </summary>
/// <typeparam name="TStreamPosition">The provider-specific stream position type.</typeparam>
public interface ICheckpointStore<TStreamPosition>
    where TStreamPosition : struct
{
    /// <summary>
    /// Gets the last stored position of the subscription.
    /// </summary>
    /// <param name="key">The subscription, connection and partition the checkpoint belongs to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The last stored position, or <see langword="null" /> when no checkpoint has been stored.</returns>
    Task<TStreamPosition?> GetLastCheckpointAsync(CheckpointKey key, CancellationToken cancellationToken = default);
    /// <summary>
    /// Stores the position the subscription has processed up to.
    /// </summary>
    /// <param name="key">The subscription, connection and partition the checkpoint belongs to.</param>
    /// <param name="streamPosition">The processed position.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the checkpoint is stored.</returns>
    Task StoreCheckpointAsync(CheckpointKey key, TStreamPosition streamPosition, CancellationToken cancellationToken = default);
}
