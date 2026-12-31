using System.Text.Json;

namespace GetRDone.Orders.Grains.ReadModels;

internal static class ReadModelSeedComparer
{
    /// <summary>
    ///     Whether the stored items hold the same data as the seed. Compared as JSON, because some of the seeded records
    ///     hold arrays, which record equality compares by reference.
    /// </summary>
    public static bool Matches<T>(this T[] stored, T[] seed)
        => JsonSerializer.SerializeToUtf8Bytes(stored).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(seed));
}
