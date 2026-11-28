namespace GetRDone.Orders.Grains.ReadModels;

/// <summary>What the staff dashboard shows of an order before it is on one of its lists.</summary>
/// <param name="ClientId">The client the order is for, as a tenant-qualified client ID.</param>
/// <param name="PropertyAddress">The property address on one line.</param>
/// <param name="FormTypeName">The form type ordered.</param>
/// <param name="OrderNumber">The order number, once the order has it.</param>
[GenerateSerializer, Immutable]
public sealed record TenantOrderDraftDetails(
    string ClientId,
    string PropertyAddress,
    string FormTypeName,
    long? OrderNumber = null);
