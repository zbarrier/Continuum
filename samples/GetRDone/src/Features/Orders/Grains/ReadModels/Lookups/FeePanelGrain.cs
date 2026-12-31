using Continuum.Orleans.Tenancy;

using GetRDone.Orders.Abstractions.ReadModels;
using GetRDone.Orders.Projections.RavenDB.FeePanel;

using Microsoft.AspNetCore.Authorization;

using Orleans.Concurrency;

using Raven.Client.Documents;

namespace GetRDone.Orders.Grains.ReadModels;

/// <summary>
///     Reads the tenant's fee panel from the RavenDB documents the Subscriptions Worker's <see cref="FeePanelProjection"/>
///     keeps, like the <see cref="UserDirectoryGrain"/>.
/// </summary>
[StatelessWorker]
[GrainType("feePanel")]
[Authorize]
public sealed class FeePanelGrain(IDocumentStore store) : Grain, IFeePanelGrain
{
    public async Task<FeePanelVendor[]> GetVendorsAsync()
    {
        TenantKey.Split(this.GetPrimaryKeyString(), out var tenantId, out _);
        if (tenantId is null)
        {
            return [];
        }

        var members = await RavenDBPrefixLoader.LoadAllAsync<FeePanelMember>(store, FeePanelMember.TenantPrefix(tenantId));
        return members
            .Select(member => new FeePanelVendor(member.VendorId, member.Name, member.LicensedStates))
            .ToArray();
    }
}
