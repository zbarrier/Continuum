using Orleans.EventSourcing;
using Orleans.Storage;

namespace Continuum.EventSourcing.Orleans.KurrentDB;

/// <summary>
///     A log-consistency provider that appends events to an <see cref="ILogConsistentStorage" /> event log.
///     <para>
///         A grain's view is built from its log. A grain with <c>[SnapshotEvery]</c> also saves snapshots of it with its
///         grain storage provider. See <see cref="LogViewAdaptor{TLogView,TLogEntry}" />.
///     </para>
/// </summary>
public class LogConsistencyProvider : ILogViewAdaptorFactory
{
    private readonly ILogConsistentStorage _logConsistentStorage;
    private readonly IServiceProvider _serviceProvider;
    private readonly ITransactionIdGenerator _transactionIdGenerator;

    /// <summary>
    ///     Initializes a new instance of LogConsistencyProvider class
    /// </summary>
    /// <param name="logConsistentStorage"></param>
    /// <param name="serviceProvider">Resolves the grain storage provider of grains that use snapshots.</param>
    /// <param name="transactionIdGenerator">Creates the transaction ID stored on every entry of an append.</param>
    public LogConsistencyProvider(ILogConsistentStorage logConsistentStorage, IServiceProvider serviceProvider, ITransactionIdGenerator transactionIdGenerator)
    {
        ArgumentNullException.ThrowIfNull(logConsistentStorage);
        ArgumentNullException.ThrowIfNull(serviceProvider);
        ArgumentNullException.ThrowIfNull(transactionIdGenerator);

        _logConsistentStorage = logConsistentStorage;
        _serviceProvider = serviceProvider;
        _transactionIdGenerator = transactionIdGenerator;
    }

    /// <inheritdoc />
    public ILogViewAdaptor<TLogView, TLogEntry> MakeLogViewAdaptor<TLogView, TLogEntry>(ILogViewAdaptorHost<TLogView, TLogEntry> hostGrain,
        TLogView initialState, string grainTypeName, IGrainStorage? grainStorage, ILogConsistencyProtocolServices services)
        where TLogView : class, new()
        where TLogEntry : class
    {
        return new LogViewAdaptor<TLogView, TLogEntry>(hostGrain, initialState, grainTypeName, services, _logConsistentStorage, _serviceProvider, _transactionIdGenerator);
    }

    /// <inheritdoc />
    /// <remarks>
    ///     When true, Orleans requires a grain storage provider for every grain. Only grains that use snapshots need one,
    ///     so it is resolved for them alone.
    /// </remarks>
    public bool UsesStorageProvider => false;
}
