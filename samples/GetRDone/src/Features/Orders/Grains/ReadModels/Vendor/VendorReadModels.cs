using System.Net;

using Continuum.CSharpFunctionalExtensions;
using Continuum.Orleans.Tenancy;

using GetRDone.Organizations.Abstractions.UserAggregate;

namespace GetRDone.Orders.Grains.ReadModels;

/// <summary>Helpers for the read models only vendor users can read: the vendor's orders and the vendor order page.</summary>
internal static class VendorReadModels
{
    /// <summary>
    ///     The vendor the signed-in user works for, from their user grain, which is always current; permission denied when
    ///     they are not a vendor user or were never added. Any other failure is returned as it is.
    /// </summary>
    public static async Task<Result<string>> GetCurrentVendorIdAsync(this Grain grain, IGrainFactory grainFactory, string? tenantId)
    {
        static Result<string> Denied() => Result.Failure<string>(RequestErrors.New(HttpStatusCode.Forbidden,
            Grpc.Core.StatusCode.PermissionDenied, "Only vendor users can see the orders assigned to vendors."));

        if (grain.GetCurrentTenantUserId(tenantId) is not { } userId)
        {
            return Denied();
        }

        var user = await grainFactory.GetGrain<IUserGrain>(userId).GetUserAsync();
        if (user.IsFailure)
        {
            return user.Error.Code == ErrorCodes.NotFound ? Denied() : Result.Failure<string>(user.Error);
        }
        return user.Value.OrganizationKind == OrganizationKind.Vendor ? Result.Success(user.Value.OrganizationId) : Denied();
    }
}
