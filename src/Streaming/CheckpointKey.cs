namespace Continuum.Streaming;

/// <summary>
/// Identifies the checkpoint of one subscription, on one source connection, for one stream partition.
/// </summary>
/// <remarks>
/// A position is only meaningful in the database it was read from, so the connection is part of the key even when the
/// checkpoints of several connections are kept in one store. All three names are permanent: renaming one starts a new
/// subscription with no checkpoint.
/// </remarks>
public sealed record CheckpointKey
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CheckpointKey"/> class.
    /// </summary>
    /// <param name="sourceConnectionName">The name of the connection the subscription reads from. Must not contain '/' or '|'.</param>
    /// <param name="subscriptionName">The subscription name.</param>
    /// <param name="partitionId">The stream partition the checkpoint belongs to. Must not contain '/'.</param>
    public CheckpointKey(string sourceConnectionName, string subscriptionName, string partitionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceConnectionName);
        ArgumentException.ThrowIfNullOrWhiteSpace(subscriptionName);
        ArgumentException.ThrowIfNullOrWhiteSpace(partitionId);
        // Stores join the three names into one key, which is only unambiguous when the outer two hold no separator.
        if (sourceConnectionName.AsSpan().ContainsAny('/', '|'))
        {
            throw new ArgumentException($"The connection name '{sourceConnectionName}' must not contain '/' or '|'.", nameof(sourceConnectionName));
        }
        if (partitionId.Contains('/'))
        {
            throw new ArgumentException($"The partition '{partitionId}' must not contain '/'.", nameof(partitionId));
        }

        SourceConnectionName = sourceConnectionName;
        SubscriptionName = subscriptionName;
        PartitionId = partitionId;
    }

    /// <summary>The name of the connection the subscription reads from.</summary>
    public string SourceConnectionName { get; }

    /// <summary>The subscription name.</summary>
    public string SubscriptionName { get; }

    /// <summary>The stream partition the checkpoint belongs to.</summary>
    public string PartitionId { get; }

    /// <summary>
    /// Formats the key as <c>{SourceConnectionName}/{SubscriptionName}/{PartitionId}</c>, for stores that keep it as text.
    /// </summary>
    public override string ToString() => $"{SourceConnectionName}/{SubscriptionName}/{PartitionId}";
}
