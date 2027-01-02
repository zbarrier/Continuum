using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;

using Continuum.Events;
using Continuum.Orleans.Events;
using Continuum.Orleans.Transactions;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Orleans.EventSourcing;
using Orleans.EventSourcing.Common;
using Orleans.Serialization;
using Orleans.Storage;

namespace Continuum.EventSourcing.Orleans;

/// <summary>
///     A log view adaptor that appends batches of entries to an <see cref="ILogConsistentStorage" /> event log and builds
///     the view by reading that log.
///     <para>
///         A grain with <see cref="SnapshotEveryAttribute" /> also saves its view to an <see cref="IGrainStorage" /> every
///         so many events, so activation reads only the events after the snapshot. The event log is the source of
///         truth: when the snapshot is missing, unreadable or from another version of the state, the view is rebuilt
///         from the log. Without the attribute, no grain storage is used.
///     </para>
///     <para>
///         A grain with <see cref="LoadMostRecentEventsOnlyAttribute" /> builds its view only from its most recent events.
///     </para>
///     <para>
///         A grain with <see cref="KeepConfirmedEventsAttribute" /> also keeps its confirmed events in memory for queries.
///     </para>
/// </summary>
/// <typeparam name="TLogView">Type of log view</typeparam>
/// <typeparam name="TLogEntry">Type of log entry</typeparam>
internal class LogViewAdaptor<TLogView, TLogEntry> : PrimaryBasedLogViewAdaptor<TLogView, TLogEntry, LogViewAdaptor<TLogView, TLogEntry>.TransactionSubmissionEntry>
    where TLogView : class, new()
    where TLogEntry : class
{
    private readonly string _grainTypeName;
    private readonly ILogConsistentStorage _logStorage;
    private readonly ITransactionIdGenerator _transactionIdGenerator;
    private readonly int? _mostRecentEventCount;
    private readonly SnapshotStore? _snapshots;
    private readonly ConfirmedEventCache<TLogView, TLogEntry>? _confirmedEvents;

    private TLogView _confirmedView = new();
    private int _confirmedVersion;
    private int _globalVersion;
    private bool _snapshotReadAttempted;

    /// <summary>
    ///     Initializes a new instance of LogViewAdaptor class
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     The grain has both <see cref="SnapshotEveryAttribute" /> and <see cref="LoadMostRecentEventsOnlyAttribute" />.
    /// </exception>
    public LogViewAdaptor(ILogViewAdaptorHost<TLogView, TLogEntry> host, TLogView initialState,
        string grainTypeName,
        ILogConsistencyProtocolServices services,
        ILogConsistentStorage logStorage,
        IServiceProvider serviceProvider,
        ITransactionIdGenerator transactionIdGenerator)
            : base(host, initialState, services)
    {
        ArgumentException.ThrowIfNullOrEmpty(grainTypeName);
        ArgumentNullException.ThrowIfNull(logStorage);
        ArgumentNullException.ThrowIfNull(serviceProvider);
        ArgumentNullException.ThrowIfNull(transactionIdGenerator);

        _grainTypeName = grainTypeName;
        _logStorage = logStorage;
        _transactionIdGenerator = transactionIdGenerator;

        var grainClass = host.GetType();
        _mostRecentEventCount = grainClass.GetCustomAttribute<LoadMostRecentEventsOnlyAttribute>(inherit: true)?.Count;
        if (grainClass.GetCustomAttribute<SnapshotEveryAttribute>(inherit: true) is { } snapshotEvery)
        {
            if (_mostRecentEventCount is not null)
            {
                throw new InvalidOperationException($"Grain {grainClass.FullName} has both [SnapshotEvery] and [LoadMostRecentEventsOnly]. A grain that loads only its most recent events never uses snapshots; remove one of them.");
            }
            _snapshots = new SnapshotStore(this, GrainStorageHelpers.GetGrainStorage(grainClass, serviceProvider), snapshotEvery);
        }
        if (grainClass.IsDefined(typeof(KeepConfirmedEventsAttribute), inherit: true))
        {
            _confirmedEvents = new ConfirmedEventCache<TLogView, TLogEntry>(_mostRecentEventCount,
                _snapshots is null ? null : serviceProvider.GetRequiredService<DeepCopier<TLogView>>());
            (host as IConfirmedHistoryHost<TLogView, TLogEntry>)?.SetConfirmedHistorySource(_confirmedEvents.GetHistory);
        }
    }

    /// <inheritdoc />
    protected override void InitializeConfirmedView(TLogView initialState)
    {
        _confirmedView = initialState;
        _confirmedVersion = 0;
        _globalVersion = 0;
        _confirmedEvents?.StartFrom(0); // null when the base constructor calls this
    }

    /// <inheritdoc />
    protected override TLogView LastConfirmedView() => _confirmedView;

    /// <inheritdoc />
    protected override int GetConfirmedVersion() => _confirmedVersion;

    /// <inheritdoc />
    /// <remarks>
    ///     Returns the entries that move the log from version <paramref name="fromVersion"/> to version
    ///     <paramref name="toVersion"/>. As versions, <paramref name="fromVersion"/> is exclusive and
    ///     <paramref name="toVersion"/> is inclusive. As zero-based log positions (the entry producing version v is at
    ///     position v - 1), the same range is <paramref name="fromVersion"/> inclusive to <paramref name="toVersion"/>
    ///     exclusive, which is how Orleans defines it.
    ///     For example, (3, 5) returns the entries that produce versions 4 and 5 (positions 3 and 4), and
    ///     (0, n) returns the whole log. Storage is not read when the grain keeps all of the entries in memory.
    /// </remarks>
    public override Task<IReadOnlyList<TLogEntry>> RetrieveLogSegment(int fromVersion, int toVersion)
        => _confirmedEvents?.Find(fromVersion, toVersion) is { } kept
            ? Task.FromResult(kept)
            : _logStorage.ReadAsync<TLogEntry>(_grainTypeName, Services.GrainId, fromVersion, toVersion - fromVersion);

    /// <inheritdoc />
    /// <remarks>
    ///     Orleans submits a batch synchronously, so the host's pending transaction (if any) belongs to this entry. Only
    ///     the entry's own event is applied to the view; the participants' events are only appended. The cause is read here
    ///     because one write can hold entries from several grain calls, so it has no single request context of its own.
    /// </remarks>
    protected override TransactionSubmissionEntry MakeSubmissionEntry(TLogEntry entry)
    {
        var source = Host as ITransactionSubmissionSource;
        return new()
        {
            Entry = entry,
            Transaction = source?.PendingTransaction,
            Cause = source?.TakeNextEventCause() ?? EventCauseContext.Current,
        };
    }

    /// <summary>A submission entry that may belong to a multi-stream transaction.</summary>
    internal sealed class TransactionSubmissionEntry : SubmissionEntry<TLogEntry>
    {
        /// <summary>The transaction the entry belongs to, or <see langword="null"/> for a normal submission.</summary>
        public TransactionSubmission? Transaction { get; init; }

        /// <summary>Why the event was produced, or <see langword="null"/> when it was raised outside any process.</summary>
        public EventCause? Cause { get; init; }
    }

    /// <summary>
    ///     Gets the batch to write: the leading normal entries, or the entries of the leading transaction. A transaction
    ///     is always written on its own so its ID and participants apply only to its entries.
    /// </summary>
    private TransactionSubmissionEntry[] GetNextBatch()
    {
        var updates = GetCurrentBatchOfUpdates();
        var transaction = updates[0].Transaction;
        var count = 1;
        while (count < updates.Length && ReferenceEquals(updates[count].Transaction, transaction))
        {
            count++;
        }
        return count == updates.Length ? updates : updates[..count];
    }

    private void UpdateConfirmedView(IReadOnlyList<TLogEntry> logEntries)
    {
        foreach (var logEntry in logEntries)
        {
            try
            {
                Host.UpdateView(_confirmedView, logEntry);
            }
            catch (Exception ex)
            {
                Services.CaughtUserCodeException("UpdateView", nameof(UpdateConfirmedView), ex);
            }
        }
        _confirmedVersion += logEntries.Count;
        _confirmedEvents?.Add(logEntries);
    }

    #region Read & Write

    /// <inheritdoc />
    protected override async Task ReadAsync()
    {
        enter_operation("ReadAsync");

        // The snapshot is tried only once, even if that fails: the log is read right after, so the view is then always at
        // least as recent as the snapshot.
        if (_snapshots is not null && !_snapshotReadAttempted)
        {
            _snapshotReadAttempted = true;
            if (await _snapshots.ReadAsync() is { } snapshot && _confirmedVersion < snapshot.LogVersion)
            {
                _confirmedView = snapshot.Snapshot;
                _confirmedVersion = snapshot.LogVersion;
                _confirmedEvents?.StartFromSnapshot(_confirmedView, _confirmedVersion);
            }
        }

        while (true)
        {
            try
            {
                await CatchUpWithLogAsync();
                LastPrimaryIssue.Resolve(Host, Services);
                break; // successful
            }
            catch (Exception ex)
            {
                LastPrimaryIssue.Record(new ReadFromLogStorageFailed { Exception = ex }, Host, Services);
            }
            Services.Log(LogLevel.Warning, "read failed {0}", LastPrimaryIssue);
            await LastPrimaryIssue.DelayBeforeRetry();
        }

        // Checked here as well as after writes, because another grain saves the events of a transaction participant,
        // which only reads them back.
        await SaveSnapshotIfDueAsync();

        exit_operation("ReadAsync");
    }

    /// <inheritdoc />
    protected override async Task<int> WriteAsync()
    {
        enter_operation("WriteAsync");

        var updates = GetNextBatch();
        var transaction = updates[0].Transaction;
        var expectedVersion = _globalVersion;
        // A new ID for every normal attempt: an unknown outcome is always settled within this call, so a retry never
        // needs to recognize an earlier attempt. A transaction keeps its own ID, which participants were told about.
        var transactionId = transaction?.TransactionId ?? _transactionIdGenerator.NewTransactionId();
        var batchAppended = false;

        try
        {
            var logEntries = updates.Select(x => x.Entry!).ToImmutableList();
            var causes = Array.ConvertAll(updates, x => x.Cause);
            _globalVersion = transaction is not null
                ? await AppendTransactionAsync(transaction, logEntries, causes, expectedVersion)
                : await _logStorage.AppendAsync(_grainTypeName, Services.GrainId, logEntries, expectedVersion, transactionId, GetStreamTargets(logEntries), causes);
            batchAppended = true;
            Services.Log(LogLevel.Debug, "write ({0} updates) success {1}", updates.Length, logEntries);
            UpdateConfirmedView(logEntries);
            LastPrimaryIssue.Resolve(Host, Services);
        }
        catch (Exception ex) when (transaction is not null && IsTransactionRejected(ex))
        {
            // Retrying cannot succeed and the grain's own version did not change, so Orleans would keep resubmitting.
            // The entries are dropped instead, and the grain reads the failure from the transaction.
            Services.Log(LogLevel.Debug, "transaction rejected {0}", ex);
            transaction.Failure = ex;
            transaction.IsConflict = ex is LogAppendConflictException;
            exit_operation("WriteAsync");
            return updates.Length;
        }
        catch (Exception ex)
        {
            LastPrimaryIssue.Record(new UpdateLogStorageFailed { Exception = ex }, Host, Services);
        }
        if (!batchAppended)
        {
            Services.Log(LogLevel.Warning, "write apparently failed {0}", LastPrimaryIssue);
            while (true) // be stubborn until we can read what is there
            {
                await LastPrimaryIssue.DelayBeforeRetry();
                try
                {
                    await CatchUpWithLogAsync();
                    // The append may have been committed even though it threw (for example, a timeout). If the
                    // entry after the expected version carries this attempt's transaction ID, the whole batch is in
                    // the log; it was just read into the confirmed view, so it must not be submitted again.
                    if (_globalVersion > expectedVersion &&
                        await _logStorage.GetTransactionIdAsync(_grainTypeName, Services.GrainId, expectedVersion + 1) == transactionId)
                    {
                        Services.Log(LogLevel.Debug, "last write ({0} updates) was actually a success", updates.Length);
                        batchAppended = true;
                    }
                    LastPrimaryIssue.Resolve(Host, Services);
                    break; // successful
                }
                catch (Exception ex)
                {
                    LastPrimaryIssue.Record(new ReadFromLogStorageFailed { Exception = ex }, Host, Services);
                }
                Services.Log(LogLevel.Warning, "read failed {0}", LastPrimaryIssue);
            }
        }

        await SaveSnapshotIfDueAsync();

        exit_operation("WriteAsync");

        return batchAppended ? updates.Length : 0;
    }

    #endregion

    /// <summary>
    ///     Brings the confirmed view up to the log's latest version.
    /// </summary>
    /// <remarks>
    ///     A grain with <see cref="LoadMostRecentEventsOnlyAttribute" /> reads only its most recent events. When the view
    ///     is further behind than those, the events in between are never read, so the view starts again from a new state.
    /// </remarks>
    private async Task CatchUpWithLogAsync()
    {
        if (_mostRecentEventCount is not { } count)
        {
            _globalVersion = await _logStorage.GetLastVersionAsync(_grainTypeName, Services.GrainId);
            if (_confirmedVersion < _globalVersion)
            {
                var logEntries = await RetrieveLogSegment(_confirmedVersion, _globalVersion);
                Services.Log(LogLevel.Debug, "read success {0}", logEntries);
                UpdateConfirmedView(logEntries);
            }
            return;
        }

        var (version, entries) = await _logStorage.ReadMostRecentAsync<TLogEntry>(_grainTypeName, Services.GrainId, count);
        Services.Log(LogLevel.Debug, "read success {0}", entries);
        _globalVersion = version;
        var firstVersion = version - entries.Count;
        if (_confirmedVersion < firstVersion)
        {
            _confirmedView = new TLogView();
            _confirmedVersion = firstVersion;
            _confirmedEvents?.StartFrom(firstVersion);
            UpdateConfirmedView(entries);
        }
        else if (_confirmedVersion < version)
        {
            UpdateConfirmedView([.. entries.Skip(_confirmedVersion - firstVersion)]);
        }
    }

    /// <summary>
    ///     Appends the grain's entries and the participants' entries in one atomic write, in the order the business
    ///     logic generated them.
    /// </summary>
    /// <returns>The grain's log version after the append.</returns>
    private async Task<int> AppendTransactionAsync(TransactionSubmission transaction, IList<TLogEntry> logEntries, EventCause?[] causes, int expectedVersion)
    {
        if (_logStorage is not IMultiStreamLogConsistentStorage multiStreamStorage)
        {
            throw new NotSupportedException("The log-consistent storage does not support multi-stream appends.");
        }
        // Stream 0 is this grain; participant i is stream i + 1.
        var streams = new List<LogStream>(transaction.Participants.Count + 1)
        {
            new(_grainTypeName, Services.GrainId, expectedVersion)
        };
        foreach (var participant in transaction.Participants)
        {
            streams.Add(new(participant.GrainId.Type.ToString()!, participant.GrainId, participant.ExpectedVersion));
        }
        // Participants may use a different event base type, so entries are appended as objects; they are serialized
        // by their runtime type. A participant's events keep the targets and causes the participant chose while it prepared.
        var records = new List<LogRecord<object>>(transaction.Records.Count);
        var nextEntry = 0;
        foreach (var record in transaction.Records)
        {
            if (record.Participant is { } participant)
            {
                records.Add(new(participant + 1, record.Event!, record.StreamTargets, record.Cause));
                continue;
            }
            records.Add(new(0, logEntries[nextEntry], GetStreamTargets(logEntries[nextEntry]), causes[nextEntry]));
            nextEntry++;
        }
        if (nextEntry != logEntries.Count)
        {
            throw new ArgumentException("The transaction's records do not match the grain's submitted events.");
        }
        var versions = await multiStreamStorage.AppendAsync(streams, records, transaction.TransactionId);
        return versions[0];
    }

    /// <summary>
    ///     Gets the validated stream targets of each entry, or <see langword="null"/> when no entry names any.
    /// </summary>
    private FormattedStreamTargets?[]? GetStreamTargets(IList<TLogEntry> logEntries)
    {
        if (Host is not IStreamTargetSource)
        {
            return null;
        }
        var targets = new FormattedStreamTargets?[logEntries.Count];
        var any = false;
        for (var index = 0; index < targets.Length; index++)
        {
            targets[index] = GetStreamTargets(logEntries[index]);
            any |= targets[index] is not null;
        }
        return any ? targets : null;
    }

    /// <summary>
    ///     Gets an event's validated stream targets from the host, or <see langword="null"/> for none.
    /// </summary>
    private FormattedStreamTargets? GetStreamTargets(object @event)
        => Host is IStreamTargetSource source ? StreamTargets.Format(Services.GrainId, source.GetStreamTargets(@event)) : null;

    /// <summary>
    ///     Whether a failed transaction append can never succeed by retrying: a participant's log moved (the grain's own
    ///     conflict is left to Orleans, which drops stale conditional entries after re-reading), or the transaction is
    ///     not valid for this storage.
    /// </summary>
    private bool IsTransactionRejected(Exception ex) => ex switch
    {
        LogAppendConflictException conflict => conflict.Conflicts.All(c => c.GrainId != Services.GrainId),
        ArgumentException or NotSupportedException => true,
        _ => false,
    };

    private async Task SaveSnapshotIfDueAsync()
    {
        if (_snapshots is not null && await _snapshots.SaveIfDueAsync(_confirmedView, _confirmedVersion))
        {
            _confirmedEvents?.StartFromSnapshot(_confirmedView, _confirmedVersion);
        }
    }

    /// <summary>
    ///     Reads and saves the grain's snapshot. The snapshot only saves reading events, so failures are recorded and
    ///     never thrown: reporting a failed save as a failed write would make Orleans append the same entries again.
    /// </summary>
    private sealed class SnapshotStore(LogViewAdaptor<TLogView, TLogEntry> adaptor, IGrainStorage storage, SnapshotEveryAttribute options)
    {
        // Each state version has its own record, so a version never has to read a state class it may not be able to
        // deserialize. The version is also stored in the record, for providers that keep one record per grain.
        // The name uses the grain type, like the event streams, because the class name can change.
        private readonly string _stateName = $"{adaptor.Services.GrainId.Type}-snapshot-v{options.Version}";

        private string? _eTag;
        private bool _recordExists;
        // Whether the fields above and below match what is stored; false until read, and after any failure.
        private bool _isCurrent;
        private int _logVersion;

        /// <summary>
        ///     Reads the stored snapshot, or returns <see langword="null"/> when it is missing, unreadable or from another
        ///     version of the state.
        /// </summary>
        public async Task<SnapshotWithMetaData<TLogView>?> ReadAsync()
        {
            var stored = new SnapshotWithMetaDataAndETag<TLogView>();
            try
            {
                await storage.ReadStateAsync(_stateName, adaptor.Services.GrainId, stored);
                adaptor.Services.Log(LogLevel.Debug, "snapshot read success {0}", stored);
                var snapshot = stored.State.SnapshotVersion == options.Version ? stored.State : null;
                _eTag = stored.ETag;
                _recordExists = stored.RecordExists;
                _logVersion = snapshot?.LogVersion ?? 0;
                _isCurrent = true;
                return snapshot;
            }
            catch (Exception ex)
            {
                // An ETag means the record was found but could not be deserialized, such as one that another version of the
                // state saved in the same record. It will never become readable, so let the next save replace it.
                _eTag = stored.ETag;
                _recordExists = _isCurrent = stored.ETag is not null;
                _logVersion = 0;
                adaptor.LastPrimaryIssue.Record(new ReadFromSnapshotStorageFailed { Exception = ex }, adaptor.Host, adaptor.Services);
                adaptor.Services.Log(LogLevel.Warning, "snapshot read failed; the log is used instead {0}", adaptor.LastPrimaryIssue);
                return null;
            }
        }

        /// <summary>
        ///     Saves the view when it is far enough past the stored snapshot. After a failed save, the next call tries again.
        /// </summary>
        /// <returns>Whether the view was saved.</returns>
        public async Task<bool> SaveIfDueAsync(TLogView view, int logVersion)
        {
            if (!IsDue(logVersion))
            {
                return false;
            }
            if (!_isCurrent)
            {
                // The ETag is unknown, and a failed save may have reached storage after all.
                await ReadAsync();
                if (!_isCurrent || !IsDue(logVersion))
                {
                    return false;
                }
            }
            try
            {
                var snapshot = new SnapshotWithMetaDataAndETag<TLogView>(view) { ETag = _eTag, RecordExists = _recordExists };
                snapshot.State.LogVersion = logVersion;
                snapshot.State.SnapshotVersion = options.Version;
                await storage.WriteStateAsync(_stateName, adaptor.Services.GrainId, snapshot);
                adaptor.Services.Log(LogLevel.Debug, "snapshot write success {0}", snapshot);
                _eTag = snapshot.ETag;
                _recordExists = snapshot.RecordExists;
                _logVersion = logVersion;
                return true;
            }
            catch (Exception ex)
            {
                _isCurrent = false;
                adaptor.LastPrimaryIssue.Record(new UpdateSnapshotStorageFailed { Exception = ex }, adaptor.Host, adaptor.Services);
                adaptor.Services.Log(LogLevel.Warning, "snapshot write failed; it is tried again later {0}", adaptor.LastPrimaryIssue);
                return false;
            }
        }

        private bool IsDue(int logVersion) => logVersion - _logVersion >= options.EventCount;
    }

    // The notification handling (Merge, OnNotificationReceived, ProcessNotifications and UpdateNotificationMessage) that
    // Orleans' own adaptors carry comes from the multi-cluster replication feature, which is not active in Orleans 7+.
    // Nothing sends these notifications, so the queue logic was removed. Cross-region freshness, if needed later,
    // should come from store subscriptions.

    #region Operation Failed Classes

    /// <summary>
    ///     Describes a connection issue that occurred when reading a snapshot.
    /// </summary>
    [GenerateSerializer, Immutable]
    public sealed class ReadFromSnapshotStorageFailed : PrimaryOperationFailed
    {
        /// <inheritdoc />
        public override string ToString()
            => $"read state from snapshot storage failed: caught {Exception.GetType().Name}: {Exception.Message}";
    }

    /// <summary>
    ///     Describes a connection issue that occurred when saving a snapshot.
    /// </summary>
    [GenerateSerializer, Immutable]
    public sealed class UpdateSnapshotStorageFailed : PrimaryOperationFailed
    {
        /// <inheritdoc />
        public override string ToString()
            => $"write state to snapshot storage failed: caught {Exception.GetType().Name}: {Exception.Message}";
    }

    /// <summary>
    ///     Describes a connection issue that occurred when reading from the primary storage.
    /// </summary>
    [GenerateSerializer, Immutable]
    public sealed class ReadFromLogStorageFailed : PrimaryOperationFailed
    {
        /// <inheritdoc />
        public override string ToString()
            => $"read logs from storage failed: caught {Exception.GetType().Name}: {Exception.Message}";
    }

    /// <summary>
    ///     Describes a connection issue that occurred when updating the primary storage.
    /// </summary>
    [GenerateSerializer, Immutable]
    public sealed class UpdateLogStorageFailed : PrimaryOperationFailed
    {
        /// <inheritdoc />
        public override string ToString()
            => $"write logs to storage failed: caught {Exception.GetType().Name}: {Exception.Message}";
    }

    #endregion

    #region Debug

#if DEBUG
    private bool operation_in_progress;
#endif

    [Conditional("DEBUG")]
    private void enter_operation(string name)
    {
#if DEBUG
        Services.Log(LogLevel.Trace, "/-- enter {0}", name);
        Debug.Assert(!operation_in_progress);
        operation_in_progress = true;
#endif
    }

    [Conditional("DEBUG")]
    private void exit_operation(string name)
    {
#if DEBUG
        Services.Log(LogLevel.Trace, "\\-- exit {0}", name);
        Debug.Assert(operation_in_progress);
        operation_in_progress = false;
#endif
    }

    #endregion

}
