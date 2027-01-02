namespace Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Tests;

public static class Constants
{
    public const string PubSubStoreName = "PubSubStore";
    public const string StreamProviderName = "KurrentDBStream-V2";
    public const string StreamProviderQueue = "test-v2-43210";
    public const string ChatNamespace = "Test.Chat-V2";

    /// <summary>
    ///     A second stream provider consuming <c>$all</c>, used to read events written outside the stream provider.
    /// </summary>
    public const string CatchupProviderName = "KurrentDBStream-All";

    /// <summary>
    ///     The KurrentDB stream name prefix the <c>$all</c> provider is filtered to, made unique per process.
    /// </summary>
    /// <remarks>
    ///     The <c>$all</c> subscription is global and the strategy allows exactly one queue, so every test in the
    ///     collection reads the same filtered log behind the same cursor. A fixed prefix would make each test replay
    ///     the events every earlier test appended, and with <c>StartFromNow = false</c> that backlog grows until
    ///     delivery no longer completes within a test's timeout. Scoping the prefix to the process keeps each run
    ///     reading only its own events.
    ///
    ///     The default stream id mapper splits a stream name on the first '-', so this must not contain one; the
    ///     separator is added where the stream name is composed.
    /// </remarks>
    public static readonly string EventSourcedStreamPrefix = $"eventsourced{Guid.NewGuid():N}";

    /// <summary>
    ///     A third stream provider consuming <c>$all</c>, used by the implicit subscription tests.
    /// </summary>
    public const string ImplicitProviderName = "KurrentDBStream-Implicit";

    /// <summary>
    ///     The KurrentDB stream name prefix the implicit subscription provider is filtered to.
    /// </summary>
    /// <remarks>
    ///     Unlike <see cref="EventSourcedStreamPrefix" /> this is a compile time constant, because
    ///     <c>[ImplicitStreamSubscription]</c> takes the stream namespace as an attribute argument and an attribute
    ///     argument cannot be generated per run. Isolation between runs still holds: the fixture starts a fresh,
    ///     auto removed container each time, so the log never carries another run's events. Isolation between tests
    ///     comes from each test using its own grain key, which is also the stream key.
    ///
    ///     The default stream id mapper splits a stream name on the first '-', so this must not contain one.
    /// </remarks>
    public const string ImplicitStreamPrefix = "implicitprojection";

    /// <summary>
    ///     The provider-qualified namespace the implicit subscription provider delivers <see cref="ImplicitStreamPrefix" /> on.
    /// </summary>
    public const string ImplicitStreamNamespace = ImplicitProviderName + ":" + ImplicitStreamPrefix;

    /// <summary>
    ///     The grain type of the orders in the business process tests. It begins with <see cref="ImplicitStreamPrefix" />
    ///     so that the implicit subscription provider reads its streams.
    /// </summary>
    public const string ProcessOrderStreamPrefix = ImplicitStreamPrefix + "order";

    /// <summary>
    ///     The grain type that issues order numbers in the business process tests, also read by the implicit subscription
    ///     provider.
    /// </summary>
    public const string ProcessNumberStreamPrefix = ImplicitStreamPrefix + "number";

    /// <summary>
    ///     The provider-qualified namespace the <c>$all</c> provider delivers <see cref="EventSourcedStreamPrefix" /> on.
    /// </summary>
    public static readonly string EventSourcedStreamNamespace = $"{CatchupProviderName}:{EventSourcedStreamPrefix}";

    /// <summary>
    ///     A stream provider reading <c>$all</c> on two databases.
    /// </summary>
    public const string FanOutProviderName = "KurrentDBStream-FanOut";

    /// <summary>
    ///     The KurrentDB stream name prefix the fan-out provider is filtered to.
    /// </summary>
    public const string FanOutStreamPrefix = "fanout";

    /// <summary>
    ///     The connection of the fan-out provider to the database the other providers use.
    /// </summary>
    public const string FanOutSharedConnection = "fanout-shared";

    /// <summary>
    ///     A second name for the database of <see cref="FanOutSharedConnection" />.
    /// </summary>
    public const string FanOutSharedConnectionAlias = "fanout-shared-alias";

    /// <summary>
    ///     The connection of the fan-out provider to the second database.
    /// </summary>
    public const string FanOutDedicatedConnection = "fanout-dedicated";

    /// <summary>
    ///     A stream provider that is only started after the events it reads have been saved.
    /// </summary>
    public const string ReplayProviderName = "KurrentDBStream-Replay";

    /// <summary>
    ///     The grain type, and so the KurrentDB stream name prefix, of the event-sourced grain the replay provider reads.
    /// </summary>
    public const string ReplayStreamPrefix = "replay";

    /// <summary>
    ///     The provider-qualified namespace the replay provider delivers <see cref="ReplayStreamPrefix" /> on.
    /// </summary>
    public const string ReplayStreamNamespace = ReplayProviderName + ":" + ReplayStreamPrefix;
}
