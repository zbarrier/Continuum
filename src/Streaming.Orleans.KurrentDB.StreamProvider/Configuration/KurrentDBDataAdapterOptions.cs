using Continuum;
using Continuum.Streaming;
using Continuum.Streaming.Orleans;
using Continuum.Streaming.Orleans.KurrentDB.StreamProvider;
using Continuum.TypeMapping;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Orleans.Runtime;

using Continuum.Serialization.Orleans;

using Orleans.Storage;

namespace Orleans.Configuration;

/// <summary>
///     Options for the KurrentDB stream data adapter, which is the serialization boundary of the stream provider.
/// </summary>
/// <remarks>
///     The data adapter owns both directions of serialization: <c>ToQueueMessage</c> on the producer side and the
///     batch container on the consumer side. The type mapper and serializer therefore belong here rather than on the
///     receiver options, so that events written by this provider are readable by the KurrentDB catch-up subscriptions.
/// </remarks>
public class KurrentDBDataAdapterOptions
{
    /// <summary>
    ///     The key used to resolve the keyed <see cref="GrainStorageSerializer" /> and <see cref="TypeMapper" /> when they
    ///     are not set. Defaults to the name of the stream provider's connection, and is required when it reads several.
    /// </summary>
    /// <remarks>
    ///     A stream provider uses one serializer and type mapper for every connection it reads. Event type names do not
    ///     depend on the connection, so stream providers can share one key and one set of registrations.
    /// </remarks>
    [Redact]
    public string? TypeMapperKey { get; set; }

    /// <summary>
    ///     The Orleans stream provider name that qualifies every delivered stream namespace.
    /// </summary>
    /// <remarks>
    ///     Defaults to the name of the stream provider these options belong to. See <see cref="KurrentDBStreamNamespace" />.
    /// </remarks>
    public string ProviderName { get; set; } = default!;

    /// <summary>
    ///     The kinds of type map entries used when resolving event type names.
    /// </summary>
    /// <remarks>
    ///     This is a <see cref="FlagsAttribute" /> enum, so a combined value is valid. The registration in
    ///     <c>AddDefaultTypeMapAttributeMappers</c> keys a mapper by each individual flag and by the exact combined
    ///     value it was called with, so this must match one of those keys. Defaulting to
    ///     <see cref="TypeMapKinds.DomainEvent" /> alone keeps the lookup working when a provider registers only that
    ///     kind; widen it to match whatever the type mapper key actually registered.
    /// </remarks>
    [Redact]
    public TypeMapKinds TypeMapKinds { get; set; } = TypeMapKinds.DomainEvent;

    /// <summary>
    ///     Used to set the KurrentDB <c>EventType</c> to the mapped name instead of the CLR type name, and to resolve
    ///     the CLR type when reading. Allows event classes to be renamed without breaking deserialization.
    /// </summary>
    [Redact]
    public ITypeMapper TypeMapper { get; set; } = default!;

    /// <summary>
    ///     The serializer used to write and read event payloads.
    /// </summary>
    [Redact]
    public IGrainStorageSerializer GrainStorageSerializer { get; set; } = default!;

    /// <summary>
    ///     The KurrentDB content type recorded on each event this provider appends.
    /// </summary>
    /// <remarks>
    ///     This describes what <see cref="GrainStorageSerializer" /> produces. The default serializer is JSON, which KurrentDB
    ///     can index and project over; change this alongside the serializer if a binary format is configured, otherwise the
    ///     server will try to read the payload as JSON.
    /// </remarks>
    public string ContentType { get; set; } = "application/json";

    /// <summary>
    ///     What the provider does when an event's type cannot be resolved by <see cref="TypeMapper" />.
    /// </summary>
    /// <remarks>
    ///     Defaults to <see cref="UnknownEventTypeBehavior.Halt" />, because an event that cannot be read is
    ///     usually a missing registration rather than a foreign event, and silently moving past it lets the checkpoint
    ///     advance beyond an event no consumer ever saw.
    /// </remarks>
    public UnknownEventTypeBehavior UnknownEventTypeBehavior { get; set; } = UnknownEventTypeBehavior.Halt;

    /// <summary>
    ///     Maps a KurrentDB stream name to the Orleans <see cref="StreamId" /> consumers subscribe to.
    /// </summary>
    /// <remarks>
    ///     Events written by this provider carry the <see cref="StreamId" /> in the KurrentDB event metadata, but
    ///     events written by the event sourcing storage do not, so for those the identity has to come from the stream
    ///     name itself. The default splits on the first '-', mapping "snack-123" to namespace "snack" and key "123".
    ///     Override this when a different naming convention is used.
    /// </remarks>
    public Func<string, StreamId> StreamIdMapper { get; set; } = DefaultStreamIdMapper;

    /// <summary>
    ///     Maps "category-key" stream names onto a <see cref="StreamId" /> of the same shape.
    /// </summary>
    /// <remarks>
    ///     Only the first '-' is treated as the separator, so keys containing '-' (such as GUIDs) survive intact. A
    ///     stream name without a separator becomes a key with an empty namespace rather than being rejected, since
    ///     failing here would break cache ingest for every stream sharing the queue.
    /// </remarks>
    public static StreamId DefaultStreamIdMapper(string streamName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(streamName, nameof(streamName));
        var separatorIndex = streamName.IndexOf('-', StringComparison.Ordinal);
        if (separatorIndex <= 0 || separatorIndex == streamName.Length - 1)
        {
            return StreamId.Create(string.Empty, streamName);
        }
        return StreamId.Create(streamName[..separatorIndex], streamName[(separatorIndex + 1)..]);
    }
}

/// <summary>
///     Resolves the serializer and type mapper for <see cref="KurrentDBDataAdapterOptions" /> from the type mapper key.
/// </summary>
public class DefaultKurrentDBDataAdapterOptionsConfigurator : IPostConfigureOptions<KurrentDBDataAdapterOptions>
{
    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    ///     Creates a new <see cref="DefaultKurrentDBDataAdapterOptionsConfigurator" />.
    /// </summary>
    public DefaultKurrentDBDataAdapterOptionsConfigurator(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    /// <inheritdoc />
    public void PostConfigure(string? name, KurrentDBDataAdapterOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.ProviderName) && !string.IsNullOrWhiteSpace(name))
        {
            options.ProviderName = name;
        }
        if (options.GrainStorageSerializer is not null && options.TypeMapper is not null)
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(options.TypeMapperKey) && !string.IsNullOrWhiteSpace(name))
        {
            // With several connections there is no way to tell which one's registrations to use.
            options.TypeMapperKey = _serviceProvider.GetKeyedService<KurrentDBStreamConnections>(name)?.Names is [var connectionName] ? connectionName : null;
        }
        if (string.IsNullOrWhiteSpace(options.TypeMapperKey))
        {
            // Validator will throw an exception, so we will let it handle it.
            return;
        }
        // Resolved without throwing so a missing registration surfaces through the validator, which names the
        // stream provider and the key that was looked for, rather than as a bare DI exception during silo start up.
        if (options.GrainStorageSerializer is null)
        {
            options.GrainStorageSerializer = _serviceProvider.GetKeyedService<IGrainStorageSerializer>(options.TypeMapperKey)!;
        }
        if (options.TypeMapper is null)
        {
            string key = options.TypeMapKinds.ToTypeMapperKey(options.TypeMapperKey);
            options.TypeMapper = _serviceProvider.GetKeyedService<ITypeMapper>(key)!;
        }
    }
}

/// <summary>
///     Validates <see cref="KurrentDBDataAdapterOptions" /> for a named stream provider.
/// </summary>
public class KurrentDBDataAdapterOptionsValidator : IConfigurationValidator
{
    private readonly KurrentDBDataAdapterOptions _options;
    private readonly string _name;

    /// <summary>
    ///     Creates a new <see cref="KurrentDBDataAdapterOptionsValidator" />.
    /// </summary>
    public KurrentDBDataAdapterOptionsValidator(KurrentDBDataAdapterOptions options, string name)
    {
        _options = options;
        _name = name;
    }

    /// <inheritdoc />
    public void ValidateConfiguration()
    {
        if (string.IsNullOrWhiteSpace(_options.ProviderName))
        {
            throw new OrleansConfigurationException($"{nameof(KurrentDBDataAdapterOptions)} on stream provider {_name} is invalid. {nameof(KurrentDBDataAdapterOptions.ProviderName)} is required.");
        }
        if (_options.ProviderName.Contains(KurrentDBStreamNamespace.Separator))
        {
            throw new OrleansConfigurationException($"{nameof(KurrentDBDataAdapterOptions)} on stream provider {_name} is invalid. {nameof(KurrentDBDataAdapterOptions.ProviderName)} \"{_options.ProviderName}\" must not contain '{KurrentDBStreamNamespace.Separator}'.");
        }
        if (_options.StreamIdMapper is null)
        {
            throw new OrleansConfigurationException($"{nameof(KurrentDBDataAdapterOptions)} on stream provider {_name} is invalid. {nameof(KurrentDBDataAdapterOptions.StreamIdMapper)} is required.");
        }
        if (string.IsNullOrWhiteSpace(_options.TypeMapperKey) && (_options.GrainStorageSerializer is null || _options.TypeMapper is null))
        {
            throw new OrleansConfigurationException($"{nameof(KurrentDBDataAdapterOptions)} on stream provider {_name} is invalid. {nameof(KurrentDBDataAdapterOptions.TypeMapperKey)} is required unless the stream provider reads a single KurrentDB connection. Set it to the key of the serializer and type mapper that every connection shares, or set {nameof(KurrentDBDataAdapterOptions.GrainStorageSerializer)} and {nameof(KurrentDBDataAdapterOptions.TypeMapper)} explicitly.");
        }
        if (_options.GrainStorageSerializer is null)
        {
            throw new OrleansConfigurationException($"{nameof(KurrentDBDataAdapterOptions)} on stream provider {_name} is invalid. {nameof(KurrentDBDataAdapterOptions.GrainStorageSerializer)} could not be resolved. Register a keyed IGrainStorageSerializer (for example with AddTypeMappedJsonGrainStorageSerializer) for \"{_options.TypeMapperKey}\" or set it explicitly.");
        }
        if (_options.TypeMapper is null)
        {
            throw new OrleansConfigurationException($"{nameof(KurrentDBDataAdapterOptions)} on stream provider {_name} is invalid. {nameof(KurrentDBDataAdapterOptions.TypeMapper)} could not be resolved. Register a keyed ITypeMapper for \"{_options.TypeMapKinds.ToTypeMapperKey(_options.TypeMapperKey ?? string.Empty)}\" or set it explicitly.");
        }
    }
}
