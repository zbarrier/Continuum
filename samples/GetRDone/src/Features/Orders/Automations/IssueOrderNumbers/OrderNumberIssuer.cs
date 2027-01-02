using Continuum.CSharpFunctionalExtensions;
using Continuum.Orleans.Tenancy;

using GetRDone.Orders.Abstractions;
using GetRDone.Orders.Abstractions.OrderNumberGeneratorAggregate;
using GetRDone.SharedKernel;

using Microsoft.Extensions.Logging;

namespace GetRDone.Orders.Automations.IssueOrderNumbers;

/// <summary>
///     The first step of giving submitted orders their numbers: asks each tenant's order number generator to issue
///     numbers to the orders submitted in a batch. Each order then reacts to the number it was issued, which the
///     generator sends to the order's stream, by assigning it to itself.
/// </summary>
/// <remarks>
///     Runs as <see cref="AutomationUser.OrderNumberAssigner"/>. The generator issues an order only one number, so
///     retrying a batch that was partly issued issues nothing twice. Only an order that can never be issued a number is
///     skipped (see <see cref="AutomationErrors.IsRetryable"/>); every other failure is retried.
/// </remarks>
public sealed partial class OrderNumberIssuer(IGrainFactory grainFactory, ILogger<OrderNumberIssuer> logger)
{
    /// <summary>Issues numbers to the <paramref name="submittedOrders"/>, each with the submission that caused it.</summary>
    /// <exception cref="OrderNumbersPendingException">Some tenants' numbers were not issued and are worth retrying.</exception>
    public async Task IssueAsync(IEnumerable<IssueOrderNumber> submittedOrders)
    {
        var tenants = submittedOrders
            .DistinctBy(order => order.OrderId, StringComparer.Ordinal)
            .GroupBy(order => TenantOf(order.OrderId), StringComparer.Ordinal);
        var issued = await Task.WhenAll(tenants.Select(tenant => IssueTenantAsync(tenant.Key, [.. tenant])));

        var pending = issued.Count(isIssued => !isIssued);
        if (pending > 0)
        {
            throw new OrderNumbersPendingException($"The order numbers of {pending} of {issued.Length} tenants are still waiting to be issued.");
        }
    }

    /// <summary>Issues the numbers of one tenant's orders.</summary>
    /// <returns><see langword="false"/> when the call is worth retrying.</returns>
    private async Task<bool> IssueTenantAsync(string tenantId, IssueOrderNumber[] orders)
    {
        AutomationUser.OrderNumberAssigner.SignIn(tenantId);
        Error error;
        try
        {
            var result = await grainFactory.GetOrderNumberGeneratorGrain(tenantId).IssueOrderNumbersAsync(orders);
            if (result.IsSuccess)
            {
                return true;
            }
            error = result.Error;
        }
        catch (Exception exception)
        {
            LogIssueThrewRetrying(exception, tenantId, orders.Length);
            return false;
        }
        if (AutomationErrors.IsRetryable(error))
        {
            LogIssueFailedRetrying(tenantId, orders.Length, error);
            return false;
        }
        if (orders.Length == 1)
        {
            LogIssueFailedSkipped(orders[0].OrderId, error);
            return true;
        }

        // One order the generator can never number (such as a corrupt ID) fails the whole call, so the orders are
        // issued one at a time to skip only that one.
        LogIssueFailedIssuingSeparately(tenantId, orders.Length, error);
        var allIssued = true;
        foreach (var order in orders)
        {
            allIssued &= await IssueTenantAsync(tenantId, [order]);
        }
        return allIssued;
    }

    private static string TenantOf(string orderId)
    {
        TenantKey.Split(orderId, out var tenantId, out _);
        return tenantId!;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Issuing the numbers of {OrderCount} orders of tenant {TenantId} failed and will be retried: {Error}")]
    private partial void LogIssueFailedRetrying(string tenantId, int orderCount, Error error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Issuing the numbers of {OrderCount} orders of tenant {TenantId} failed and will be retried.")]
    private partial void LogIssueThrewRetrying(Exception exception, string tenantId, int orderCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Issuing the numbers of {OrderCount} orders of tenant {TenantId} failed, so they are issued one at a time: {Error}")]
    private partial void LogIssueFailedIssuingSeparately(string tenantId, int orderCount, Error error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Order {OrderId} can never be issued a number and is skipped: {Error}")]
    private partial void LogIssueFailedSkipped(string orderId, Error error);
}
