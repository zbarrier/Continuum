namespace Continuum.Streaming.Orleans.KurrentDB.StreamProvider;

/// <summary>
///     A queue of the stream provider: one KurrentDB stream read on one connection.
/// </summary>
/// <param name="Name">The name of the queue, unique within the stream provider.</param>
/// <param name="ConnectionName">The name of the KurrentDB connection the queue is read on.</param>
/// <param name="StreamName">The KurrentDB stream backing the queue.</param>
public sealed record KurrentDBQueue(string Name, string ConnectionName, string StreamName);
