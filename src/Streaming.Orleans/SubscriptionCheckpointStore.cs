namespace Continuum.Streaming.Orleans;

/// <summary>
/// <see cref="ICheckpointStore{TStreamPosition}"/> backed by <see cref="SubscriptionCheckpointGrain{TPosition}"/>, so
/// checkpoints can be persisted with any Orleans grain storage provider.
/// </summary>
/// <remarks>
/// Each subscription partition is its own grain, keyed <c>{sourceConnectionName}/{subscriptionName}/{partitionId}</c>.
/// </remarks>
/// <typeparam name="TPosition">The provider-specific stream position type.</typeparam>
/// <param name="grainFactory">The grain factory.</param>
public sealed class SubscriptionCheckpointStore<TPosition>(IGrainFactory grainFactory) : ICheckpointStore<TPosition>
    where TPosition : struct, IComparable<TPosition>
{
    private readonly IGrainFactory _grainFactory = grainFactory ?? throw new ArgumentNullException(nameof(grainFactory));

    /// <inheritdoc/>
    public Task<TPosition?> GetLastCheckpointAsync(CheckpointKey key, CancellationToken cancellationToken = default)
        => GetGrain(key).GetCheckpointAsync(cancellationToken);

    /// <inheritdoc/>
    public Task StoreCheckpointAsync(CheckpointKey key, TPosition streamPosition, CancellationToken cancellationToken = default)
        => GetGrain(key).StoreCheckpointAsync(streamPosition, cancellationToken);

    private ISubscriptionCheckpointGrain<TPosition> GetGrain(CheckpointKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _grainFactory.GetGrain<ISubscriptionCheckpointGrain<TPosition>>(key.ToString());
    }
}
