using Orleans.Concurrency;

namespace GetRDone.Orders.Abstractions.ReadModels;

/// <summary>
///     The vendors on the tenant's fee panel, which the AMC assigns orders to, projected from the Organizations feature's
///     vendor events. It is eventually consistent; ask the vendor's grain whether a vendor is registered.
/// </summary>
public interface IFeePanelGrain : IGrainWithStringKey
{
    [ReadOnly]
    Task<FeePanelVendor[]> GetVendorsAsync();
}

/// <summary>A vendor on the tenant's fee panel, with the states it is licensed to appraise in.</summary>
[GenerateSerializer, Immutable]
public sealed record FeePanelVendor(
    string VendorId,
    string Name,
    string[] LicensedStates);
