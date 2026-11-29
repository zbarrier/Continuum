using Continuum.Orleans.Tenancy;

using GetRDone.Organizations.Abstractions.VendorAggregate;

using Raven.Client.Documents;
using Raven.Client.Documents.Session;

namespace GetRDone.Orders.Projections.RavenDB.FeePanel;

/// <summary>
///     Projects the registered vendors into the tenant's fee panel, one <see cref="FeePanelMember"/> per vendor. The
///     Subscriptions Worker runs it on the vendor streams. Vendors are never changed once registered, so an event seen
///     again leaves its document as it is.
/// </summary>
public sealed class FeePanelProjection(IDocumentStore store) : RavenDBProjection(store)
{
    protected override async Task ApplyAsync(IAsyncDocumentSession session, IReadOnlyList<object> events, CancellationToken cancellationToken)
    {
        var registrations = events.OfType<VendorRegistered>().ToArray();
        if (registrations.Length == 0)
        {
            return;
        }

        var members = await session.LoadAsync<FeePanelMember>(
            registrations.Select(registered => FeePanelMember.IdFor(registered.VendorId)).Distinct(), cancellationToken);

        foreach (var registered in registrations)
        {
            var id = FeePanelMember.IdFor(registered.VendorId);
            if (members[id] is not null)
            {
                continue;
            }

            TenantKey.Split(registered.VendorId, out var tenantId, out _);
            var member = new FeePanelMember
            {
                Id = id,
                // Vendor IDs are always tenant-qualified; one that isn't would be on no tenant's fee panel.
                TenantId = tenantId ?? "",
                VendorId = registered.VendorId,
                Name = registered.Name,
                LicensedStates = registered.LicensedStates
            };
            await session.StoreAsync(member, string.Empty, id, cancellationToken);
            members[id] = member;
        }
    }
}
