using Continuum.CSharpFunctionalExtensions;
using Continuum.Orleans.Tenancy;

using GetRDone.Organizations.Abstractions.UserAggregate;

namespace GetRDone.Orders.Grains.ReadModels;

/// <summary>Helpers for the read models of a client's users: the client's lists and the client order page.</summary>
internal static class ClientReadModels
{
    /// <summary>
    ///     The signed-in user, from their user grain, which is always current, when they are a user of a client; the
    ///     <paramref name="denied"/> error when they are not or were never added. Any other failure is returned as it is.
    /// </summary>
    public static async Task<Result<UserDetails>> GetCurrentClientUserAsync(
        this Grain grain, IGrainFactory grainFactory, string? tenantId, Func<Error> denied)
    {
        if (grain.GetCurrentTenantUserId(tenantId) is not { } userId)
        {
            return Result.Failure<UserDetails>(denied());
        }

        var user = await grainFactory.GetGrain<IUserGrain>(userId).GetUserAsync();
        if (user.IsFailure)
        {
            return Result.Failure<UserDetails>(user.Error.Code == ErrorCodes.NotFound ? denied() : user.Error);
        }
        return user.Value.OrganizationKind == OrganizationKind.Client ? user : Result.Failure<UserDetails>(denied());
    }
}
