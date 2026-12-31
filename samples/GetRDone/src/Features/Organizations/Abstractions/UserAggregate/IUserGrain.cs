using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain.Orleans;

using Orleans.Concurrency;

namespace GetRDone.Organizations.Abstractions.UserAggregate;

/// <summary>
///     A user of the tenant, one of its clients or one of its vendors, keyed by their user ID
///     (<c>{TenantId}|{UserGuid}</c>, the GUID being their IdentityServer subject), so their events go to the stream
///     <c>user-{TenantId}|{UserGuid}</c>. A user belongs to one organization for good. Other grains ask a user's grain who
///     they are, such as to check what they may do; read models that only show their name use the user directory instead.
/// </summary>
public partial interface IUserGrain : IEventDrivenGrain
{
    /// <summary>
    ///     Gets who the user is and where they belong, or fails with not found before they are added. It interleaves with
    ///     the user's other calls, so a user being added can check who they report to, even themselves, without a deadlock.
    /// </summary>
    [AlwaysInterleave]
    Task<Result<UserDetails>> GetUserAsync();
}

/// <summary>The kind of organization a user belongs to.</summary>
[GenerateSerializer]
public enum OrganizationKind
{
    /// <summary>The AMC itself; the user is one of its staff or an automation account.</summary>
    Tenant,

    /// <summary>One of the AMC's clients.</summary>
    Client,

    /// <summary>One of the AMC's vendors.</summary>
    Vendor
}

/// <summary>Who a user is and where they belong.</summary>
/// <param name="UserId">The user's ID, <c>{TenantId}|{UserGuid}</c>.</param>
/// <param name="OrganizationKind">The kind of organization the user belongs to.</param>
/// <param name="OrganizationId">The tenant ID of a tenant user, or the client or vendor ID of a client or vendor user.</param>
/// <param name="DisplayName">The name the user is shown by.</param>
/// <param name="Title">The user's job title.</param>
/// <param name="Email">The user's email address.</param>
/// <param name="Roles">The roles the user is given.</param>
/// <param name="ReportsToUserId">The user they report to, if any, who belongs to the same organization.</param>
[Alias("Organizations.UserDetails.V1"), GenerateSerializer, Immutable]
public sealed record UserDetails(
    string UserId,
    OrganizationKind OrganizationKind,
    string OrganizationId,
    string DisplayName,
    string Title,
    string Email,
    string[] Roles,
    string? ReportsToUserId);

[GenerateSerializer, Immutable]
public abstract class UserEvent : DomainEvent;
