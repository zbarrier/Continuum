using Raven.Client.Documents;
using Raven.Client.Documents.Indexes;

namespace GetRDone.Orders.Projections.RavenDB;

/// <summary>Deploys the indexes of the order projections, such as the staff dashboard's lists.</summary>
public static class OrderProjectionIndexes
{
    /// <summary>Creates the indexes, or updates those whose definition changed, in the store's database.</summary>
    public static Task CreateAsync(IDocumentStore store, CancellationToken cancellationToken = default)
        => IndexCreation.CreateIndexesAsync(typeof(OrderProjectionIndexes).Assembly, store, token: cancellationToken);
}
