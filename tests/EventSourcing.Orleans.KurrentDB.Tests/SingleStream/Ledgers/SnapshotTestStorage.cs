using System.Collections.Concurrent;
using System.Text.Json;

using Orleans.Storage;

namespace Continuum.EventSourcing.Orleans.KurrentDB.Tests.SingleStream.Ledgers;

/// <summary>
///     Grain storage that tests can inspect, fill and make fail. Its records are static because the test cluster has two
///     silos in one process; tests stay independent by using their own grain IDs.
/// </summary>
public sealed class SnapshotTestStorage : IGrainStorage
{
    public const string Name = "SnapshotTestStorage";

    private const string UnreadableWithETag = "not json, but the ETag is returned";

    private static readonly ConcurrentDictionary<(string StateName, GrainId GrainId), (string Json, string ETag)> s_records = new();
    private static readonly ConcurrentDictionary<GrainId, bool> s_failingReads = new();
    private static readonly ConcurrentDictionary<GrainId, bool> s_failingWrites = new();
    private static readonly ConcurrentDictionary<GrainId, int> s_writeCounts = new();

    public static T? Find<T>(string stateName, GrainId grainId) where T : class
        => s_records.TryGetValue((stateName, grainId), out var record) ? JsonSerializer.Deserialize<T>(record.Json) : null;

    public static void Put<T>(string stateName, GrainId grainId, T state)
        => s_records[(stateName, grainId)] = (JsonSerializer.Serialize(state), Guid.NewGuid().ToString());

    /// <summary>
    ///     Stores a record that cannot be deserialized. <paramref name="returnsETag"/> is whether a read still returns the
    ///     record's ETag before it fails, as Continuum's KurrentDB grain storage does.
    /// </summary>
    public static void PutUnreadable(string stateName, GrainId grainId, bool returnsETag)
        => s_records[(stateName, grainId)] = (returnsETag ? UnreadableWithETag : "not json", Guid.NewGuid().ToString());

    public static int WriteCount(GrainId grainId) => s_writeCounts.GetValueOrDefault(grainId);

    public static void FailNextRead(GrainId grainId) => s_failingReads[grainId] = true;

    /// <summary>Makes the next write throw, either without storing anything or after the record was stored.</summary>
    public static void FailNextWrite(GrainId grainId, bool afterStoring) => s_failingWrites[grainId] = afterStoring;

    public Task ReadStateAsync<T>(string stateName, GrainId grainId, IGrainState<T> grainState)
    {
        if (s_failingReads.TryRemove(grainId, out _))
        {
            throw new IOException("The read failed.");
        }
        if (s_records.TryGetValue((stateName, grainId), out var record))
        {
            if (record.Json == UnreadableWithETag)
            {
                grainState.ETag = record.ETag;
            }
            grainState.State = JsonSerializer.Deserialize<T>(record.Json)!;
            grainState.ETag = record.ETag;
            grainState.RecordExists = true;
        }
        return Task.CompletedTask;
    }

    public Task WriteStateAsync<T>(string stateName, GrainId grainId, IGrainState<T> grainState)
    {
        var fails = s_failingWrites.TryRemove(grainId, out var afterStoring);
        if (fails && !afterStoring)
        {
            throw new IOException("The write failed.");
        }
        var storedETag = s_records.TryGetValue((stateName, grainId), out var record) ? record.ETag : null;
        if (storedETag != grainState.ETag)
        {
            throw new InconsistentStateException("The ETag does not match.", storedETag, grainState.ETag);
        }
        var eTag = Guid.NewGuid().ToString();
        s_records[(stateName, grainId)] = (JsonSerializer.Serialize(grainState.State), eTag);
        s_writeCounts.AddOrUpdate(grainId, 1, (_, count) => count + 1);
        if (fails)
        {
            throw new IOException("The write timed out after it was stored.");
        }
        grainState.ETag = eTag;
        grainState.RecordExists = true;
        return Task.CompletedTask;
    }

    public Task ClearStateAsync<T>(string stateName, GrainId grainId, IGrainState<T> grainState) => throw new NotSupportedException();
}
