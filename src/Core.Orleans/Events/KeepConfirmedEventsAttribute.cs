namespace Continuum.Orleans.Events;

/// <summary>
///     Makes an event-sourced grain keep the confirmed events it has read or saved in memory while it is active, so
///     queries can build read models from them without reading storage.
/// </summary>
/// <remarks>
///     <para>
///         The events stay in memory until the grain deactivates, so use this for grains with short logs, or together
///         with <see cref="SnapshotEveryAttribute" />, which drops the events a snapshot already includes. A grain with
///         <see cref="LoadMostRecentEventsOnlyAttribute" /> keeps only its most recent events.
///     </para>
///     <para>
///         It never causes a read: the grain keeps only events it reads or saves anyway. Events that are not confirmed,
///         such as those prepared for a multi-stream transaction, are never included.
///     </para>
///     <para>
///         The kept events are returned without being copied. Treat them, and the snapshot, as read-only.
///     </para>
///     <para>
///         Continuum's log-consistency providers support this. Other providers ignore it.
///     </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
public sealed class KeepConfirmedEventsAttribute : Attribute;
