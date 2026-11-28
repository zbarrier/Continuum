using Continuum.CSharpFunctionalExtensions;

namespace GetRDone.Orders.Grains.ReadModels;

/// <summary>Helpers for the read models that return a page of rows.</summary>
internal static class ReadModelPages
{
    /// <summary>Fails with invalid argument unless the page is valid.</summary>
    public static Result EnsureValidPage(int skip, int take)
        => skip >= 0 && take >= 1
            ? Result.Success()
            : Result.Failure(RequestErrors.NewInvalidArg("Skip must not be negative and take must be at least one."));
}
