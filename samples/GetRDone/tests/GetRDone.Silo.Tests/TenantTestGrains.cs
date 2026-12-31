using Orleans.Concurrency;

namespace GetRDone.Silo.Tests;

/// <summary>A test grain that is called by clients and by <see cref="ITenantCallerGrain"/>.</summary>
public interface ITenantTargetGrain : IGrainWithStringKey
{
    Task<string> GetKeyAsync();
}

public sealed class TenantTargetGrain : Grain, ITenantTargetGrain
{
    public Task<string> GetKeyAsync() => Task.FromResult(this.GetPrimaryKeyString());
}

/// <summary>A test grain that calls a <see cref="ITenantTargetGrain"/>, to test calls from one grain to another.</summary>
public interface ITenantCallerGrain : IGrainWithStringKey
{
    Task<string> CallAsync(string targetKey);

    Task<string> CallWorkerAsync(string workerKey);
}

public sealed class TenantCallerGrain : Grain, ITenantCallerGrain
{
    public Task<string> CallAsync(string targetKey) => GrainFactory.GetGrain<ITenantTargetGrain>(targetKey).GetKeyAsync();

    public Task<string> CallWorkerAsync(string workerKey) => GrainFactory.GetGrain<ITenantWorkerGrain>(workerKey).GetKeyAsync();
}

/// <summary>
///     A stateless worker test grain, keyed by tenant like the read model query grains, to test that tenant isolation
///     checks stateless workers too.
/// </summary>
public interface ITenantWorkerGrain : IGrainWithStringKey
{
    Task<string> GetKeyAsync();
}

[StatelessWorker]
public sealed class TenantWorkerGrain : Grain, ITenantWorkerGrain
{
    public Task<string> GetKeyAsync() => Task.FromResult(this.GetPrimaryKeyString());
}
