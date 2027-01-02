using Continuum.Events;
using Continuum.Orleans.Events;
using System.Buffers;
using System.Globalization;
using System.Text.Json;

namespace Continuum.Orleans.KurrentDB;

/// <summary>
///     Reads and writes the JSON document KurrentDB stores in an event's metadata slot.
/// </summary>
/// <remarks>
///     <para>
///         The metadata slot is shared. The KurrentDB client injects "$traceId" and "$spanId" into it whenever an
///         event is appended while an <see cref="System.Diagnostics.Activity" /> is recording, merging them with
///         whatever the caller supplied. A producer therefore cannot treat the slot as its own, and a consumer cannot
///         treat a non-empty slot as proof of who wrote it.
///     </para>
///     <para>
///         KurrentDB's own projections also read it: "$correlationId" is what the <c>$by_correlation_id</c> system
///         projection groups events by. Names that begin with "$" belong to KurrentDB, and the ones this codec writes
///         are used exactly as KurrentDB defines them.
///     </para>
///     <para>
///         Reading lifts the reserved entries onto their own values and passes everything else through as
///         metadata. Values are surfaced as text: JSON is a structured format, but this contract deliberately does not
///         interpret structure, because nothing here knows what type a nested value was meant to be. Callers that need
///         structure should put it in the event payload, where the type mapper and serde resolve it properly.
///     </para>
/// </remarks>
public static class KurrentDBEventMetadataCodec
{
    /// <summary>
    ///     The metadata name the KurrentDB client writes the W3C trace id to.
    /// </summary>
    public const string TraceIdName = "$traceId";

    /// <summary>
    ///     The metadata name the KurrentDB client writes the W3C span id to.
    /// </summary>
    public const string SpanIdName = "$spanId";

    /// <summary>
    ///     The metadata name the business process's identifier is written under, which KurrentDB's
    ///     <c>$by_correlation_id</c> projection reads by default.
    /// </summary>
    public const string CorrelationIdName = "$correlationId";

    /// <summary>
    ///     The metadata name KurrentDB defines for the identifier of the event that caused this one.
    /// </summary>
    public const string CausationIdName = "$causationId";

    /// <summary>
    ///     The metadata name the Orleans stream id is written under by the stream provider.
    /// </summary>
    /// <remarks>
    ///     This is an ordinary metadata name rather than a reserved one. The provider appends every stream to a shared
    ///     queue stream, so the Orleans stream id cannot be recovered from the KurrentDB stream name and has to travel
    ///     with the event. Keeping it unreserved means it survives a read/write round trip unchanged and stays visible
    ///     to consumers, and its absence is what identifies an event written by someone else.
    /// </remarks>
    public const string OrleansStreamIdName = "orleansStreamingId";

    /// <summary>
    ///     The metadata name the producing transaction's identifier is written under.
    /// </summary>
    /// <remarks>
    ///     Every event has its own <c>$all</c> position, and the log does not record which events were appended
    ///     together, so the grouping has to be recorded by the producer. These names are unreserved so that they
    ///     survive a read/write round trip and stay readable by anything consuming the log directly.
    /// </remarks>
    public const string TransactionIdName = "transactionId";

    /// <summary>
    ///     The metadata name the transaction's total event count is written under, counting every stream it wrote to.
    /// </summary>
    public const string TransactionSizeName = "transactionSize";

    /// <summary>
    ///     The metadata name the count of the transaction's events for this event's own stream is written under.
    /// </summary>
    public const string TransactionPartitionSizeName = "transactionPartitionSize";

    /// <summary>
    ///     The metadata name this event's ordinal within its stream's part of the transaction is written under.
    /// </summary>
    public const string TransactionPartitionIndexName = "transactionPartitionIndex";

    /// <summary>
    ///     The metadata name the coordinating grain's identifier is written under. Informational only.
    /// </summary>
    public const string TransactionCoordinatorIdName = "transactionCoordinatorId";

    /// <summary>
    ///     The metadata name the additional stream targets are written under, as a string holding a JSON array of grain
    ///     identifiers.
    /// </summary>
    /// <remarks>
    ///     KurrentDB's multi-stream append reads metadata as a flat map of string values and rejects an array, so the
    ///     targets are written as text rather than as a JSON array.
    /// </remarks>
    public const string StreamTargetsName = "streamTargets";

    /// <summary>
    ///     The metadata name the event-scoped stream targets are written under, as a string holding a JSON array of
    ///     grain identifiers. Written as text for the same reason as <see cref="StreamTargetsName"/>.
    /// </summary>
    public const string EventScopedStreamTargetsName = "eventScopedStreamTargets";

    // Utf8JsonWriter writes straight into an IBufferWriter, avoiding the intermediate copy a MemoryStream needs.
    // A transaction-only document is about 141 bytes and one carrying tracing about 218, so 256 covers both with
    // room for a few extra entries before the buffer has to grow.
    private const int InitialBufferSize = 256;

    /// <summary>
    ///     Reads an event's metadata document.
    /// </summary>
    /// <param name="metadata">The raw metadata bytes as read from KurrentDB.</param>
    /// <returns>
    ///     The producer's entries, with the reserved tracing and cause entries and the transaction grouping lifted onto
    ///     the typed properties of the result. Never <see langword="null" />.
    /// </returns>
    /// <remarks>
    ///     Metadata that is absent, empty, or not a JSON object yields empty metadata rather than throwing. A silo
    ///     normally sees every event on the log, including events written by applications that use the slot for
    ///     something else entirely, and one unreadable document must not stall the queue.
    /// </remarks>
    public static EventMetadata Read(ReadOnlySpan<byte> metadata)
    {
        if (metadata.IsEmpty)
        {
            return EventMetadata.Empty;
        }
        try
        {
            var reader = new Utf8JsonReader(metadata);
            using var document = JsonDocument.ParseValue(ref reader);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return EventMetadata.Empty;
            }
            string? traceId = null;
            string? spanId = null;
            string? correlationId = null;
            string? causationId = null;
            string? transactionId = null;
            string? transactionSize = null;
            string? partitionSize = null;
            string? partitionIndex = null;
            string? coordinatorId = null;
            List<string?>? streamTargets = null;
            List<string?>? eventScopedStreamTargets = null;
            List<KeyValuePair<string, string?>>? values = null;
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.NameEquals(TraceIdName))
                {
                    traceId = ReadValue(property.Value);
                    continue;
                }
                if (property.NameEquals(SpanIdName))
                {
                    spanId = ReadValue(property.Value);
                    continue;
                }
                if (property.NameEquals(CorrelationIdName))
                {
                    correlationId = ReadValue(property.Value);
                    continue;
                }
                if (property.NameEquals(CausationIdName))
                {
                    causationId = ReadValue(property.Value);
                    continue;
                }
                // Lifted onto Transaction rather than left in the bag, so the grouping has one representation and
                // consumers are not tempted to re-parse it out of metadata.
                if (property.NameEquals(TransactionIdName))
                {
                    transactionId = ReadValue(property.Value);
                    continue;
                }
                if (property.NameEquals(TransactionSizeName))
                {
                    transactionSize = ReadValue(property.Value);
                    continue;
                }
                if (property.NameEquals(TransactionPartitionSizeName))
                {
                    partitionSize = ReadValue(property.Value);
                    continue;
                }
                if (property.NameEquals(TransactionPartitionIndexName))
                {
                    partitionIndex = ReadValue(property.Value);
                    continue;
                }
                if (property.NameEquals(TransactionCoordinatorIdName))
                {
                    coordinatorId = ReadValue(property.Value);
                    continue;
                }
                if (property.NameEquals(StreamTargetsName))
                {
                    streamTargets = ReadStreamTargets(property.Value);
                    continue;
                }
                if (property.NameEquals(EventScopedStreamTargetsName))
                {
                    eventScopedStreamTargets = ReadStreamTargets(property.Value);
                    continue;
                }
                // Create drops the remaining reserved names, so any the client adds later cannot leak into the bag.
                (values ??= []).Add(new KeyValuePair<string, string?>(property.Name, ReadValue(property.Value)));
            }
            var transaction = ReadTransaction(transactionId, transactionSize, partitionSize, partitionIndex);
            return EventMetadata.Create(values, traceId, spanId, transaction, coordinatorId, streamTargets, eventScopedStreamTargets,
                correlationId, causationId);
        }
        catch (JsonException)
        {
            return EventMetadata.Empty;
        }
    }

    /// <summary>
    ///     Builds the transaction grouping from its metadata entries, or <see langword="null" /> when the event does
    ///     not carry a usable one.
    /// </summary>
    /// <remarks>
    ///     A partially written or malformed group is discarded rather than half trusted. Reporting no transaction
    ///     leaves a consumer treating the event as ungrouped, which is the safe reading; surfacing a bad count could
    ///     instead leave a consumer waiting for events that will never arrive.
    /// </remarks>
    private static TransactionInfo? ReadTransaction(string? transactionId, string? transactionSize, string? partitionSize, string? partitionIndex)
    {
        if (transactionId is null || !Guid.TryParse(transactionId, out var id))
        {
            return null;
        }
        if (!TryParseCount(transactionSize, out var size) || !TryParseCount(partitionSize, out var partition) || !TryParseCount(partitionIndex, out var index))
        {
            return null;
        }
        // A group that does not describe a consistent shape cannot be assembled, so it is safer to ignore it.
        var transaction = new TransactionInfo(id, size, partition, index);
        return transaction.IsValid ? transaction : null;
    }

    private static bool TryParseCount(string? value, out int result)
        => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out result);

    /// <summary>
    ///     Reads the stream targets from the string that holds their JSON array, or <see langword="null" /> when there
    ///     are none.
    /// </summary>
    /// <remarks>
    ///     Malformed targets are ignored rather than failing the whole document, so the event's other metadata is kept.
    ///     Entries that are not strings are skipped.
    /// </remarks>
    private static List<string?>? ReadStreamTargets(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String)
        {
            return null;
        }
        try
        {
            using var document = JsonDocument.Parse(value.GetString()!);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }
            var targets = new List<string?>();
            foreach (var target in document.RootElement.EnumerateArray())
            {
                if (target.ValueKind == JsonValueKind.String)
                {
                    targets.Add(target.GetString());
                }
            }
            return targets;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Writes a metadata document for an event being appended, or <see langword="null" /> when there is nothing to write.
    /// </summary>
    /// <param name="metadata">The producer supplied metadata. Reserved names are ignored.</param>
    /// <param name="transaction">
    ///     The transaction the event is being appended in, or <see langword="null" /> to write none. Recorded here
    ///     because the event store cannot distinguish the events of one append from another once they are written.
    /// </param>
    /// <param name="transactionCoordinatorId">
    ///     The coordinating grain's identifier, written only alongside <paramref name="transaction"/>.
    /// </param>
    /// <param name="streamTargets">Additional grain identifiers whose streams should receive the whole transaction.</param>
    /// <param name="eventScopedStreamTargets">Additional grain identifiers whose streams should receive only this event.</param>
    /// <param name="cause">The business process the event belongs to and the event it reacts to, or <see langword="null" />.</param>
    /// <remarks>
    ///     Tracing is deliberately not written here. The client injects it during the append, merging it into this
    ///     document, and it is the only component that knows the activity actually in effect at that moment.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="transaction"/> does not describe a consistent group.</exception>
    public static byte[]? Write(IEventMetadata? metadata, TransactionInfo? transaction = null, string? transactionCoordinatorId = null,
        IReadOnlyList<string>? streamTargets = null, IReadOnlyList<string>? eventScopedStreamTargets = null, EventCause? cause = null)
    {
        transaction?.EnsureValid(nameof(transaction));
        var hasMetadata = metadata is not null && metadata.Count > 0;
        var hasTargets = streamTargets is { Count: > 0 } || eventScopedStreamTargets is { Count: > 0 };
        if (!hasMetadata && transaction is null && !hasTargets && cause is null)
        {
            return null;
        }
        var buffer = new ArrayBufferWriter<byte>(InitialBufferSize);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            if (hasMetadata)
            {
                WriteEntries(writer, metadata!);
            }
            WriteCause(writer, cause?.CorrelationId, cause?.CausationId);
            if (transaction is { } info)
            {
                WriteTransaction(writer, info, transactionCoordinatorId);
            }
            WriteStreamTargets(writer, StreamTargetsName, streamTargets);
            WriteStreamTargets(writer, EventScopedStreamTargetsName, eventScopedStreamTargets);
            writer.WriteEndObject();
        }
        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>
    ///     Writes a metadata document that round trips everything the metadata carries, including tracing.
    /// </summary>
    /// <param name="metadata">The metadata to write, or <see langword="null" /> when there is none.</param>
    /// <returns>The document bytes, or <see langword="null" /> when there was nothing to write.</returns>
    /// <remarks>
    ///     This is for storing metadata that was already read back from the log, such as when caching an event, where
    ///     the tracing context belongs to the original append and must survive. It is the opposite of
    ///     <see cref="Write(IEventMetadata?, TransactionInfo?, string?, IReadOnlyList{string}?, IReadOnlyList{string}?, EventCause?)" />, which omits tracing because the client
    ///     injects the live activity's context during an append.
    /// </remarks>
    public static byte[]? WriteAll(IEventMetadata? metadata)
    {
        if (metadata is null)
        {
            return null;
        }
        // EventMetadata.Create only accepts a complete, valid TransactionInfo, but another IEventMetadata may not, so
        // a partial or inconsistent grouping is rejected rather than written.
        TransactionInfo? transaction = metadata.TransactionId is { } id &&
            metadata.TransactionSize is { } size &&
            metadata.TransactionPartitionSize is { } partitionSize &&
            metadata.TransactionPartitionIndex is { } partitionIndex
                ? new TransactionInfo(id, size, partitionSize, partitionIndex)
                : null;
        transaction?.EnsureValid(nameof(metadata));
        if (metadata.Count == 0 && transaction is null && metadata.TraceId is null && metadata.SpanId is null && metadata.CorrelationId is null &&
            metadata.CausationId is null && metadata.StreamTargets.Count == 0 && metadata.EventScopedStreamTargets.Count == 0)
        {
            return null;
        }
        var buffer = new ArrayBufferWriter<byte>(InitialBufferSize);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            WriteEntries(writer, metadata);
            if (metadata.TraceId is { } traceId)
            {
                writer.WriteString(TraceIdName, traceId);
            }
            if (metadata.SpanId is { } spanId)
            {
                writer.WriteString(SpanIdName, spanId);
            }
            WriteCause(writer, metadata.CorrelationId, metadata.CausationId);
            if (transaction is { } info)
            {
                WriteTransaction(writer, info, metadata.TransactionCoordinatorId);
            }
            WriteStreamTargets(writer, StreamTargetsName, metadata.StreamTargets);
            WriteStreamTargets(writer, EventScopedStreamTargetsName, metadata.EventScopedStreamTargets);
            writer.WriteEndObject();
        }
        return buffer.WrittenSpan.ToArray();
    }

    private static void WriteEntries(Utf8JsonWriter writer, IEventMetadata metadata)
    {
        foreach (var (name, value) in metadata)
        {
            if (IEventMetadata.IsReservedName(name))
            {
                continue;
            }
            writer.WriteString(name, value);
        }
    }

    private static void WriteCause(Utf8JsonWriter writer, string? correlationId, string? causationId)
    {
        if (correlationId is not null)
        {
            writer.WriteString(CorrelationIdName, correlationId);
        }
        if (causationId is not null)
        {
            writer.WriteString(CausationIdName, causationId);
        }
    }

    private static void WriteTransaction(Utf8JsonWriter writer, TransactionInfo info, string? coordinatorId)
    {
        // Written as strings so the sizes read back the same way every other metadata value does. Invariant culture
        // keeps the text identical on every silo regardless of its locale.
        writer.WriteString(TransactionIdName, info.TransactionId.ToString("D", CultureInfo.InvariantCulture));
        writer.WriteString(TransactionSizeName, info.TransactionSize.ToString(CultureInfo.InvariantCulture));
        writer.WriteString(TransactionPartitionSizeName, info.TransactionPartitionSize.ToString(CultureInfo.InvariantCulture));
        writer.WriteString(TransactionPartitionIndexName, info.TransactionPartitionIndex.ToString(CultureInfo.InvariantCulture));
        if (!string.IsNullOrEmpty(coordinatorId))
        {
            writer.WriteString(TransactionCoordinatorIdName, coordinatorId);
        }
    }

    private static void WriteStreamTargets(Utf8JsonWriter writer, string name, IReadOnlyList<string>? streamTargets)
    {
        if (streamTargets is not { Count: > 0 })
        {
            return;
        }
        var buffer = new ArrayBufferWriter<byte>();
        using (var targets = new Utf8JsonWriter(buffer))
        {
            targets.WriteStartArray();
            foreach (var target in streamTargets)
            {
                targets.WriteStringValue(target);
            }
            targets.WriteEndArray();
        }
        writer.WriteString(name, buffer.WrittenSpan);
    }

    /// <summary>
    ///     Surfaces a JSON value as text without interpreting its structure.
    /// </summary>
    /// <remarks>
    ///     Numbers and booleans keep their raw JSON text so they round trip. Objects and arrays keep their raw JSON
    ///     too, so nothing is silently dropped, but they are never parsed into anything. Null becomes a null value,
    ///     which <see cref="EventMetadata.Create(IEnumerable{KeyValuePair{string, string}})" /> then skips.
    /// </remarks>
    private static string? ReadValue(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => value.GetRawText(),
        };
    }
}
