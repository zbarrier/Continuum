using Continuum.Streaming;

namespace GetRDone.Orders.Projections.RavenDB;

/// <summary>
///     How far a projection's subscription has processed, stored in the projection's own database so a batch's read models
///     and its checkpoint are saved together (see <see cref="RavenDBProjection"/>).
/// </summary>
public sealed class ProjectionCheckpoint
{
    /// <summary>The document ID, <c>ProjectionCheckpoints/{sourceConnectionName}/{subscriptionName}/{partitionId}</c>.</summary>
    public string Id { get; set; } = "";

    /// <summary>The position the subscription has processed up to.</summary>
    public ulong Position { get; set; }

    /// <summary>The document ID of a checkpoint.</summary>
    public static string IdFor(CheckpointKey key) => $"ProjectionCheckpoints/{key}";
}
