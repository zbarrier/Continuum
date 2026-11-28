using System.Net;

using Continuum.CSharpFunctionalExtensions;

using GetRDone.Orders.Abstractions;

using ManagedCode.Orleans.Identity.Core.Extensions;

namespace GetRDone.Orders.Grains.ReadModels;

/// <summary>Helpers for the read models only the AMC's staff can read: the staff dashboard and the staff order page.</summary>
internal static class StaffReadModels
{
    /// <summary>Fails with permission denied unless the current user is one of the AMC's staff.</summary>
    public static Result EnsureStaff(this Grain grain)
        => grain.GetCurrentUser().IsInAnyRole(StaffRoles.Staff)
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only the AMC's staff can see orders they did not start."));
}
